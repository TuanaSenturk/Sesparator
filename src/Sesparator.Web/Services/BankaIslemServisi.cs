using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Sesparator.Web.Data;
using Sesparator.Web.Helpers;
using Sesparator.Web.Models;
using Sesparator.Web.Models.Api;

namespace Sesparator.Web.Services;

public class BankaIslemServisi
{
    private static readonly CultureInfo Tr = new("tr-TR");

    // Tutarlar veritabanında 2 ondalıkla tutulur (Precision(18, 2)). 0,004 TL gibi bir tutar kontrolden geçip
    // 0,00 TL olarak kaydedilmesin diye kuruştan küçük kısım baştan reddedilir.
    private const string KurusHatasi = "Tutar en fazla 2 ondalık basamaklı (kuruş) olabilir.";
    private static bool KurusluMu(decimal tutar) => tutar == decimal.Round(tutar, 2);

    private readonly UygulamaDbContext _db;
    private readonly IMemoryCache _onbellek;
    private readonly KayitliAliciDogrulayici _aliciDogrulayici;

    public BankaIslemServisi(UygulamaDbContext db, IMemoryCache onbellek, KayitliAliciDogrulayici aliciDogrulayici)
    {
        _db = db;
        _onbellek = onbellek;
        _aliciDogrulayici = aliciDogrulayici;
    }

    // Limit yönetici panelinden değişebildiği için her kontrolde veritabanından okunur
    private async Task<decimal> GunlukSesliLimitAsync() =>
        await _db.SistemAyarlari.Select(a => (decimal?)a.GunlukSesliLimit).FirstOrDefaultAsync() ?? 10000m;
    public Task<List<Hesap>> HesaplarAsync(string kullaniciId) =>
        _db.Hesaplar.AsNoTracking()
            .Where(h => h.KullaniciId == kullaniciId)
            .OrderBy(h => h.HesapTuru)
            .ToListAsync();

    public Task<List<KayitliAlici>> AlicilarAsync(string kullaniciId) =>
        _db.KayitliAlicilar.AsNoTracking()
            .Where(k => k.KullaniciId == kullaniciId)
            .ToListAsync();

    // Sesli transfer her zaman TL vadesiz hesaptan yapılır
    public Task<Hesap?> VadesizHesapAsync(string kullaniciId) =>
        _db.Hesaplar.AsNoTracking()
            .Where(h => h.KullaniciId == kullaniciId && h.HesapTuru == HesapTuru.Vadesiz && h.ParaBirimi == "TRY")
            .OrderBy(h => h.Id)
            .FirstOrDefaultAsync();

    // Bugün sesle yapılmış, tamamlanmış giden transferlerin toplamı
    public async Task<decimal> BugunkuSesliTransferAsync(int hesapId)
    {
        var bugun = DateTime.Today;
        return await _db.Islemler
            .Where(i => i.HesapId == hesapId
                     && i.IslemTuru == IslemTuru.GidenTransfer
                     && i.Kanal == IslemKanali.Ses
                     && i.Durum == IslemDurumu.Tamamlandi
                     && i.Tarih >= bugun)
            .SumAsync(i => (decimal?)i.Tutar) ?? 0m;
    }

    public async Task<TransferKontrolSonucu> TransferKontrolEtAsync(
        string kullaniciId, decimal? tutar, string? aliciTakmaAd, IReadOnlyList<KayitliAlici> alicilar)
    {
        if (tutar is null || tutar <= 0)
            return TransferKontrolSonucu.Hata("Ne kadar göndermek istediğinizi anlayamadım.");

        if (!KurusluMu(tutar.Value))
            return TransferKontrolSonucu.Hata(KurusHatasi);

        var alici = alicilar.FirstOrDefault(a =>
            string.Compare(a.TakmaAd, aliciTakmaAd?.Trim(), Tr, CompareOptions.IgnoreCase) == 0);
        if (alici is null)
            return TransferKontrolSonucu.Hata("Bu kişi kayıtlı alıcılarınız arasında yok.");

        var hesap = await VadesizHesapAsync(kullaniciId);
        if (hesap is null)
            return TransferKontrolSonucu.Hata("Transfer yapılabilecek bir vadesiz hesabınız bulunamadı.");

        if (hesap.Bakiye < tutar)
            return TransferKontrolSonucu.Hata($"Bakiyeniz yetersiz. Vadesiz hesabınızda {Bicim.Para(hesap.Bakiye)} var.");

        var bugunku = await BugunkuSesliTransferAsync(hesap.Id);
        var limit = await GunlukSesliLimitAsync();
        if (bugunku + tutar > limit)
            return TransferKontrolSonucu.Hata(
                $"Günlük sesli işlem limitiniz {Bicim.Para(limit)}. " +
                $"Bugün en fazla {Bicim.Para(limit - bugunku)} daha gönderebilirsiniz.");

        return TransferKontrolSonucu.Tamam(new BekleyenTransfer
        {
            HesapId = hesap.Id,
            KayitliAliciId = alici.Id,
            AliciAdSoyad = alici.AdSoyad,
            AliciIban = alici.Iban,
            Tutar = tutar.Value
        });
    }

    // ---------------- Kart borcu ----------------

    // Her müşterinin tek kartı var (kart ekleme ekranı/API'si yok); birden fazla olursa ilki kullanılır
    private IQueryable<Kart> KartSorgusu(string kullaniciId) =>
        _db.Kartlar.Where(k => k.KullaniciId == kullaniciId).OrderBy(k => k.Id);

    public Task<Kart?> KartAsync(string kullaniciId) =>
        KartSorgusu(kullaniciId).AsNoTracking().FirstOrDefaultAsync();

    // Kartlarım sayfası ve GET /api/kartlar için
    public Task<List<Kart>> KartlarAsync(string kullaniciId) =>
        KartSorgusu(kullaniciId).AsNoTracking().ToListAsync();

    // tutar null ise borcun tamamı ödenir
    public async Task<KartOdemeKontrolSonucu> KartOdemeKontrolEtAsync(string kullaniciId, decimal? tutar)
    {
        var kart = await KartAsync(kullaniciId);
        if (kart is null)
            return KartOdemeKontrolSonucu.Hata("Size ait bir kredi kartı bulunamadı.");

        if (kart.Borc <= 0)
            return KartOdemeKontrolSonucu.Hata("Kartınızın ödenecek borcu bulunmuyor.");

        var odenecek = tutar ?? kart.Borc;
        if (odenecek <= 0)
            return KartOdemeKontrolSonucu.Hata("Ne kadar ödemek istediğinizi anlayamadım.");

        if (!KurusluMu(odenecek))
            return KartOdemeKontrolSonucu.Hata(KurusHatasi);

        if (odenecek > kart.Borc)
            return KartOdemeKontrolSonucu.Hata(
                $"Kart borcunuz {Bicim.Para(kart.Borc)}. Borcunuzdan fazlasını ödeyemezsiniz.");

        var hesap = await VadesizHesapAsync(kullaniciId);
        if (hesap is null)
            return KartOdemeKontrolSonucu.Hata("Ödeme yapılabilecek bir vadesiz hesabınız bulunamadı.");

        if (hesap.Bakiye < odenecek)
            return KartOdemeKontrolSonucu.Hata($"Bakiyeniz yetersiz. Vadesiz hesabınızda {Bicim.Para(hesap.Bakiye)} var.");

        return new KartOdemeKontrolSonucu
        {
            Basarili = true,
            HesapId = hesap.Id,
            MaskeliKartNo = kart.MaskeliKartNo,
            Tutar = odenecek
        };
    }

    // Kontrolden geçen kart ödemesini "Beklemede" olarak kaydeder, eski bekleyen işlemler iptal edilir.
    // Kart ödemesi kullanıcının kendi borcuna gittiği için günlük sesli limite sayılmaz.
    public async Task<int> BekleyenKartOdemesiKaydetAsync(string kullaniciId, KartOdemeKontrolSonucu o)
    {
        await EskiBekleyenleriIptalEtAsync(kullaniciId);

        var islem = new Islem
        {
            HesapId = o.HesapId,
            IslemTuru = IslemTuru.KartBorcOdeme,
            Tutar = o.Tutar,
            AliciIban = null,
            Aciklama = $"Kart borcu ödemesi ({o.MaskeliKartNo})",   // örnek verilerle aynı biçim
            Tarih = DateTime.Now,
            Kanal = IslemKanali.Ses,
            Durum = IslemDurumu.Beklemede
        };
        _db.Islemler.Add(islem);
        await _db.SaveChangesAsync();
        return islem.Id;
    }

    // Mobil borç ödeme formu: onay sorulmaz, işlem hemen KartOdemesiGerceklestirAsync ile tamamlanır.
    // Asistanda onay bekleyen işlemlere dokunmaz (form transferiyle aynı davranış).
    public async Task<int> FormKartOdemesiKaydetAsync(KartOdemeKontrolSonucu o)
    {
        var islem = new Islem
        {
            HesapId = o.HesapId,
            IslemTuru = IslemTuru.KartBorcOdeme,
            Tutar = o.Tutar,
            AliciIban = null,
            Aciklama = $"Kart borcu ödemesi ({o.MaskeliKartNo})",
            Tarih = DateTime.Now,
            Kanal = IslemKanali.Web,
            Durum = IslemDurumu.Beklemede
        };
        _db.Islemler.Add(islem);
        await _db.SaveChangesAsync();
        return islem.Id;
    }

    // Onaylanan kart ödemesini gerçekleştirir: vadesiz hesaptan düşer, kart borcundan düşer
    public async Task<TransferSonucu> KartOdemesiGerceklestirAsync(string kullaniciId, int islemId)
    {
        var islem = await _db.Islemler.Include(i => i.Hesap)
            .FirstOrDefaultAsync(i => i.Id == islemId
                                   && i.Hesap!.KullaniciId == kullaniciId
                                   && i.IslemTuru == IslemTuru.KartBorcOdeme);
        if (islem is null)
            return new TransferSonucu { Mesaj = "Onaylanacak işlem bulunamadı." };

        if (islem.Durum != IslemDurumu.Beklemede)
            return new TransferSonucu { Mesaj = "Bu işlem artık onay beklemiyor." };

        var hesap = islem.Hesap!;
        var kart = await KartSorgusu(kullaniciId).FirstOrDefaultAsync();   // takipli: borç güncellenecek

        // Onay gelene kadar bakiye ya da borç değişmiş olabilir: tekrar kontrol et
        string? hata = null;
        if (kart is null)
            hata = "Size ait bir kredi kartı bulunamadı.";
        else if (islem.Tutar > kart.Borc)
            hata = $"Kart borcunuz {Bicim.Para(kart.Borc)} olarak değişti, ödeme yapılmadı.";
        else if (hesap.Bakiye < islem.Tutar)
            hata = $"Bakiyeniz yetersiz. Vadesiz hesabınızda {Bicim.Para(hesap.Bakiye, hesap.ParaBirimi)} var.";

        if (hata is not null)
        {
            islem.Durum = IslemDurumu.Basarisiz;
            await _db.SaveChangesAsync();
            return new TransferSonucu { Mesaj = hata };
        }

        hesap.Bakiye -= islem.Tutar;
        kart!.Borc -= islem.Tutar;
        islem.Durum = IslemDurumu.Tamamlandi;
        islem.Tarih = DateTime.Now;

        // Tek SaveChanges: hesap, kart ve işlem birlikte kaydedilir
        await _db.SaveChangesAsync();

        var kalan = kart.Borc == 0 ? "Kart borcunuz kalmadı." : $"Kalan kart borcunuz {Bicim.Para(kart.Borc)}.";
        return new TransferSonucu
        {
            Basarili = true,
            Mesaj = $"Kart borcunuza {Bicim.Para(islem.Tutar)} ödendi. {kalan} " +
                    $"Vadesiz hesabınızın yeni bakiyesi {Bicim.Para(hesap.Bakiye, hesap.ParaBirimi)}."
        };
    }


    // ---------------- Aylık harcama ----------------

    // Seçilen ayda tamamlanan giden transferler ve kart borcu ödemeleri.
    // Gelen transferler, iptal edilen ve onay bekleyen işlemler harcama sayılmaz.
    public async Task<AylikHarcamaOzeti> AylikHarcamaAsync(string kullaniciId, int yil, int ay)
    {
        var baslangic = new DateTime(yil, ay, 1);
        var bitis = baslangic.AddMonths(1);

        var islemler = await _db.Islemler.AsNoTracking()
            .Where(i => i.Hesap!.KullaniciId == kullaniciId
                     && i.Hesap.ParaBirimi == "TRY"
                     && i.Durum == IslemDurumu.Tamamlandi
                     && (i.IslemTuru == IslemTuru.GidenTransfer || i.IslemTuru == IslemTuru.KartBorcOdeme)
                     && i.Tarih >= baslangic && i.Tarih < bitis)
            .OrderByDescending(i => i.Tarih)
            .ThenByDescending(i => i.Id)
            .ToListAsync();

        var transferler = islemler.Where(i => i.IslemTuru == IslemTuru.GidenTransfer).ToList();

        // En çok para gönderilen IBAN; kayıtlı alıcılardan biriyse takma adıyla söylenir
        var enCok = transferler
            .Where(i => i.AliciIban != null)
            .GroupBy(i => i.AliciIban!)
            .Select(g => new { Iban = g.Key, Toplam = g.Sum(i => i.Tutar) })
            .OrderByDescending(g => g.Toplam)
            .FirstOrDefault();

        string? takmaAd = null;
        if (enCok is not null)
            takmaAd = await _db.KayitliAlicilar.AsNoTracking()
                .Where(k => k.KullaniciId == kullaniciId && k.Iban == enCok.Iban)
                .Select(k => k.TakmaAd)
                .FirstOrDefaultAsync();

        return new AylikHarcamaOzeti
        {
            TransferSayisi = transferler.Count,
            TransferToplami = transferler.Sum(i => i.Tutar),
            KartOdemeToplami = islemler.Where(i => i.IslemTuru == IslemTuru.KartBorcOdeme).Sum(i => i.Tutar),
            EnCokGonderilen = takmaAd,
            EnCokGonderilenTutar = takmaAd is null ? 0 : enCok!.Toplam,
            Islemler = islemler
        };
    }


    // ---------------- Sesle kayıtlı alıcı ekleme ----------------

    private const string AliciEklemeOrnegi = "\"Annemi Ayşe Yılmaz, IBAN TR12 3456 ... olarak kayıtlı alıcılara ekle\"";

    // Onay bekleyen alıcı Islemler tablosuna yazılamaz (para hareketi değil): 5 dakika bellekte tutulur
    private static string BekleyenAliciAnahtari(string kullaniciId) => $"bekleyen-alici:{kullaniciId}";

    // Web formu ve API ile aynı kurallar: önce KayitliAliciGirdisi'ndeki attribute'lar, sonra veritabanı kontrolleri
    public async Task<AliciKontrolSonucu> AliciKontrolEtAsync(
        string kullaniciId, string? takmaAd, string? adSoyad, string? iban)
    {
        // Takma ad söylenmediyse alıcı adı soyadıyla kaydedilir ("Ali Demir'i ekle, IBAN ...")
        if (string.IsNullOrWhiteSpace(takmaAd))
            takmaAd = adSoyad;

        var eksikler = new List<string>();
        if (string.IsNullOrWhiteSpace(adSoyad)) eksikler.Add("adını soyadını");
        if (string.IsNullOrWhiteSpace(iban)) eksikler.Add("IBAN'ını");
        if (eksikler.Count > 0)
        {
            var kisi = string.IsNullOrWhiteSpace(takmaAd) ? "Yeni alıcıyı" : $"{takmaAd.Trim()} kişisini";
            return AliciKontrolSonucu.Hata(
                $"{kisi} eklemek için alıcının {string.Join(" ve ", eksikler)} da söyleyin. " +
                $"Örneğin: {AliciEklemeOrnegi}.");
        }

        var girdi = new KayitliAliciGirdisi { TakmaAd = takmaAd!, AdSoyad = adSoyad!, Iban = iban! };

        // [Required], [StringLength], [RegularExpression], [TurkIban]: STT'nin yanlış duyduğu IBAN burada yakalanır
        var hatalar = new List<ValidationResult>();
        if (!Validator.TryValidateObject(girdi, new ValidationContext(girdi), hatalar, validateAllProperties: true))
            return AliciKontrolSonucu.Hata(string.Join(" ", hatalar.Select(h => h.ErrorMessage)));

        girdi.Temizle();

        // Aynı takma ad, aynı IBAN, kendi hesabı
        var hata = await VeritabaniHatasiAsync(kullaniciId, girdi);
        return hata is null ? AliciKontrolSonucu.Tamam(girdi) : AliciKontrolSonucu.Hata(hata);
    }

    private async Task<string?> VeritabaniHatasiAsync(string kullaniciId, KayitliAliciGirdisi girdi)
    {
        var durum = new ModelStateDictionary();
        await _aliciDogrulayici.DogrulaAsync(durum, kullaniciId, girdi);
        return durum.IsValid
            ? null
            : string.Join(" ", durum.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
    }

    // Aynı anda tek bekleyen işlem: onay bekleyen transfer ya da kart ödemesi varsa iptal edilir
    public async Task BekleyenAliciKaydetAsync(string kullaniciId, KayitliAliciGirdisi girdi)
    {
        await EskiBekleyenleriIptalEtAsync(kullaniciId);
        await _db.SaveChangesAsync();
        _onbellek.Set(BekleyenAliciAnahtari(kullaniciId), girdi, OnayBeklemeSuresi);
    }

    public KayitliAliciGirdisi? BekleyenAlici(string kullaniciId) =>
        _onbellek.Get<KayitliAliciGirdisi>(BekleyenAliciAnahtari(kullaniciId));

    public void BekleyenAliciIptalEt(string kullaniciId) =>
        _onbellek.Remove(BekleyenAliciAnahtari(kullaniciId));

    // Onaylanan alıcıyı kaydeder
    public async Task<TransferSonucu> AliciEkleAsync(string kullaniciId)
    {
        var girdi = BekleyenAlici(kullaniciId);
        if (girdi is null)
            return new TransferSonucu { Mesaj = "Onaylanacak işlem bulunamadı." };

        // Aynı alıcı iki kez eklenmesin
        BekleyenAliciIptalEt(kullaniciId);

        // Onay gelene kadar aynı alıcı formdan ya da API'den eklenmiş olabilir: tekrar kontrol et
        var hata = await VeritabaniHatasiAsync(kullaniciId, girdi);
        if (hata is not null)
            return new TransferSonucu { Mesaj = hata };

        _db.KayitliAlicilar.Add(new KayitliAlici
        {
            TakmaAd = girdi.TakmaAd,
            AdSoyad = girdi.AdSoyad,
            Iban = girdi.Iban,
            KullaniciId = kullaniciId
        });
        await _db.SaveChangesAsync();

        return new TransferSonucu
        {
            Basarili = true,
            Mesaj = $"{girdi.AdSoyad}, {girdi.TakmaAd} adıyla kayıtlı alıcılarınıza eklendi. " +
                    "Artık bu kişiye sesle para gönderebilirsiniz."
        };
    }


    // ---------------- Onay / iptal akışı ----------------

    // Onay bekleyen sesli transfer bu süreden eskiyse "evet" ile onaylanamaz
    private static readonly TimeSpan OnayBeklemeSuresi = TimeSpan.FromMinutes(5);

    // Onay bekleyen sesli işlemler: para transferi ya da kart borcu ödemesi
    private IQueryable<Islem> BekleyenSesliIslemler(string kullaniciId) =>
        _db.Islemler.Where(i => i.Hesap!.KullaniciId == kullaniciId
                             && (i.IslemTuru == IslemTuru.GidenTransfer || i.IslemTuru == IslemTuru.KartBorcOdeme)
                             && i.Kanal == IslemKanali.Ses
                             && i.Durum == IslemDurumu.Beklemede);

    // Aynı anda en fazla bir bekleyen sesli işlem olsun diye eskiler iptal edilir (SaveChanges çağıran metotta).
    // Onay bekleyen alıcı ekleme de bellekten silinir.
    private async Task EskiBekleyenleriIptalEtAsync(string kullaniciId)
    {
        _onbellek.Remove(BekleyenAliciAnahtari(kullaniciId));

        var eskiler = await BekleyenSesliIslemler(kullaniciId).ToListAsync();
        foreach (var eski in eskiler)
            eski.Durum = IslemDurumu.IptalEdildi;
    }

    // Kullanıcının son 5 dakika içindeki, onay bekleyen sesli işlemi
    public Task<Islem?> BekleyenSesliIslemAsync(string kullaniciId)
    {
        var sinir = DateTime.Now - OnayBeklemeSuresi;
        return BekleyenSesliIslemler(kullaniciId).AsNoTracking()
            .Where(i => i.Tarih >= sinir)
            .OrderByDescending(i => i.Tarih)
            .FirstOrDefaultAsync();
    }

    // Kontrolden geçen transferi "Beklemede" olarak kaydeder, kullanıcının eski bekleyen işlemleri iptal edilir.
    public async Task<int> BekleyenTransferKaydetAsync(string kullaniciId, BekleyenTransfer t)
    {
        await EskiBekleyenleriIptalEtAsync(kullaniciId);

        var islem = new Islem
        {
            HesapId = t.HesapId,
            IslemTuru = IslemTuru.GidenTransfer,
            Tutar = t.Tutar,
            AliciIban = t.AliciIban,
            Aciklama = $"{t.AliciAdSoyad} (sesli)",
            Tarih = DateTime.Now,
            Kanal = IslemKanali.Ses,
            Durum = IslemDurumu.Beklemede
        };
        _db.Islemler.Add(islem);
        await _db.SaveChangesAsync();
        return islem.Id;
    }

    public async Task<bool> BekleyenIslemIptalEtAsync(string kullaniciId, int islemId)
    {
        var islem = await _db.Islemler.FirstOrDefaultAsync(i =>
            i.Id == islemId && i.Hesap!.KullaniciId == kullaniciId && i.Durum == IslemDurumu.Beklemede);
        if (islem is null)
            return false;

        islem.Durum = IslemDurumu.IptalEdildi;
        await _db.SaveChangesAsync();
        return true;
    }

    // Onaylanan transferi gerçekleştirir. Sesli onay akışı ve mobil para gönderme formu ortak kullanır.
    public async Task<TransferSonucu> TransferGerceklestirAsync(string kullaniciId, int islemId)
    {
        // Takipli sorgu: hesap ve işlemde yapılan değişiklikler SaveChanges ile kaydedilecek
        // Sadece giden transfer: kart borcu ödemesi KartOdemesiGerceklestirAsync ile yapılır
        var islem = await _db.Islemler.Include(i => i.Hesap)
            .FirstOrDefaultAsync(i => i.Id == islemId
                                   && i.Hesap!.KullaniciId == kullaniciId
                                   && i.IslemTuru == IslemTuru.GidenTransfer);
        if (islem is null)
            return new TransferSonucu { Mesaj = "Onaylanacak işlem bulunamadı." };

        // Aynı işlem iki kez onaylanamaz
        if (islem.Durum != IslemDurumu.Beklemede)
            return new TransferSonucu { Mesaj = "Bu işlem artık onay beklemiyor." };

        var hesap = islem.Hesap!;

        // Onay gelene kadar bakiye ya da günlük toplam değişmiş olabilir: tekrar kontrol et
        string? hata = null;
        if (hesap.Bakiye < islem.Tutar)
        {
            hata = $"Bakiyeniz yetersiz. Vadesiz hesabınızda {Bicim.Para(hesap.Bakiye, hesap.ParaBirimi)} var.";
        }
        else if (islem.Kanal == IslemKanali.Ses)
        {
            var bugunku = await BugunkuSesliTransferAsync(hesap.Id);
            var limit = await GunlukSesliLimitAsync();
            if (bugunku + islem.Tutar > limit)
                hata = $"Günlük sesli işlem limitiniz {Bicim.Para(limit)}. " +
                    $"Bugün en fazla {Bicim.Para(limit - bugunku)} daha gönderebilirsiniz.";
                    }

        if (hata is not null)
        {
            islem.Durum = IslemDurumu.Basarisiz;
            await _db.SaveChangesAsync();
            return new TransferSonucu { Mesaj = hata };
        }

        hesap.Bakiye -= islem.Tutar;
        islem.Durum = IslemDurumu.Tamamlandi;
        islem.Tarih = DateTime.Now;

        // Alıcının IBAN'ı sistemdeki bir TL hesabına aitse para o hesaba da eklenir
        var aliciIban = IbanYardimcisi.Normallestir(islem.AliciIban);
        var aliciHesap = aliciIban.Length == 0
            ? null
            : await _db.Hesaplar.FirstOrDefaultAsync(h => h.Iban == aliciIban && h.ParaBirimi == "TRY" && h.Id != hesap.Id);
        if (aliciHesap is not null)
        {
            var gonderen = await _db.Users.AsNoTracking()
                .Where(u => u.Id == kullaniciId)
                .Select(u => u.Ad + " " + u.Soyad)
                .FirstOrDefaultAsync();

            aliciHesap.Bakiye += islem.Tutar;
            _db.Islemler.Add(new Islem
            {
                HesapId = aliciHesap.Id,
                IslemTuru = IslemTuru.GelenTransfer,
                Tutar = islem.Tutar,
                AliciIban = null,
                Aciklama = $"{gonderen} (gelen transfer)",
                Tarih = islem.Tarih,
                Kanal = islem.Kanal,
                Durum = IslemDurumu.Tamamlandi
            });
        }

        // Tek SaveChanges: gönderen, alıcı ve işlem kayıtları ya birlikte kaydedilir ya hiçbiri
        await _db.SaveChangesAsync();

        return new TransferSonucu
        {
            Basarili = true,
            Mesaj = $"Transfer tamamlandı. {Bicim.Para(islem.Tutar)} gönderildi. " +
                    $"Vadesiz hesabınızın yeni bakiyesi {Bicim.Para(hesap.Bakiye, hesap.ParaBirimi)}."
        };
    }
    public async Task<int> FormTransferKaydetAsync(BekleyenTransfer t, string? aciklama)
    {
        var islem = new Islem
        {
            HesapId = t.HesapId,
            IslemTuru = IslemTuru.GidenTransfer,
            Tutar = t.Tutar,
            AliciIban = t.AliciIban,
            Aciklama = string.IsNullOrWhiteSpace(aciklama)
                ? t.AliciAdSoyad
                : $"{t.AliciAdSoyad} – {aciklama.Trim()}",
            Tarih = DateTime.Now,
            Kanal = IslemKanali.Web,          // sesli değil → sesli limite sayılmaz
            Durum = IslemDurumu.Beklemede     // TransferGerceklestirAsync bunu tamamlayacak
        };
        _db.Islemler.Add(islem);
        await _db.SaveChangesAsync();
        return islem.Id;
    }
}