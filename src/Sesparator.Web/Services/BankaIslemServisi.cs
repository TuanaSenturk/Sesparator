using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Sesparator.Web.Data;
using Sesparator.Web.Helpers;
using Sesparator.Web.Models;
using Sesparator.Web.Models.Api;

namespace Sesparator.Web.Services;

public class BankaIslemServisi
{
    private static readonly CultureInfo Tr = new("tr-TR");

    private readonly UygulamaDbContext _db;
    private readonly decimal _gunlukSesliLimit;

    public BankaIslemServisi(UygulamaDbContext db)
    {
        _db = db;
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


    // ---------------- Onay / iptal akışı ----------------

    // Onay bekleyen sesli transfer bu süreden eskiyse "evet" ile onaylanamaz
    private static readonly TimeSpan OnayBeklemeSuresi = TimeSpan.FromMinutes(5);

    // Onay bekleyen sesli işlemler: para transferi ya da kart borcu ödemesi
    private IQueryable<Islem> BekleyenSesliIslemler(string kullaniciId) =>
        _db.Islemler.Where(i => i.Hesap!.KullaniciId == kullaniciId
                             && (i.IslemTuru == IslemTuru.GidenTransfer || i.IslemTuru == IslemTuru.KartBorcOdeme)
                             && i.Kanal == IslemKanali.Ses
                             && i.Durum == IslemDurumu.Beklemede);

    // Aynı anda en fazla bir bekleyen sesli işlem olsun diye eskiler iptal edilir (SaveChanges çağıran metotta)
    private async Task EskiBekleyenleriIptalEtAsync(string kullaniciId)
    {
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