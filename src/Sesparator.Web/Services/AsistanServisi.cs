using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Unicode;
using Sesparator.Web.Data;
using Sesparator.Web.Helpers;
using Sesparator.Web.Models;
using Sesparator.Web.Models.Api;

namespace Sesparator.Web.Services;

public class AsistanServisi
{
    private static readonly CultureInfo Tr = new("tr-TR");

    // Onay bekleyen bir işlem varken bu kelimeler Gemini'ye gitmeden yakalanır
    private static readonly HashSet<string> OnayKelimeleri = ["evet", "onaylıyorum", "onayla", "tamam"];
    private static readonly HashSet<string> IptalKelimeleri = ["vazgeç", "iptal", "hayır"];

    // "..., takma adı Komşum olsun" / "takma ad: İş arkadaşım"
    // Gemini bu kalıptaki takma adı her seferinde yakalayamadığı için cümleden okunur
    private static readonly Regex TakmaAdKalibi = new(
        @"takma\s+ad[ıi]?\s*[:\-]?\s*(?<ad>[^,.;!?]+?)(?:\s+(?:olsun|olarak|diye)\b|\s*[,.;!?]|\s*$)",
        RegexOptions.IgnoreCase);

    // Metinde rakamlarla yazılmış IBAN ("TR97 0006 4000 ..."): Gemini zaman zaman bir rakamı atlıyordu
    private static readonly Regex IbanKalibi = new(@"\bTR(?:\s*\d){24}\b", RegexOptions.IgnoreCase);

    // Uzun cümleler onay/iptal cevabı sayılmaz, yeni komut olarak Gemini'ye gider
    private const int OnayCevabiEnFazlaKelime = 5;

    // IslemBilgisi alanındaki Türkçe karakterler ç gibi kaçışlarla yazılmasın
    private static readonly JsonSerializerOptions JsonAyarlari = new()
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    private readonly INiyetServisi _niyetServisi;
    private readonly BankaIslemServisi _banka;
    private readonly UygulamaDbContext _db;

    public AsistanServisi(INiyetServisi niyetServisi, BankaIslemServisi banka, UygulamaDbContext db)
    {
        _niyetServisi = niyetServisi;
        _banka = banka;
        _db = db;
    }

    public async Task<AsistanYaniti> MesajIsleAsync(string kullaniciId, string metin)
    {
        var (yanit, islemBilgisi) = await YanitUretAsync(kullaniciId, metin);
        await LogYazAsync(kullaniciId, metin, yanit.Niyet, islemBilgisi, yanit.Mesaj);
        return yanit;
    }

    // Gemini hata verdiğinde de konuşma kaydedilir (yönetici panelindeki anlaşılamayan komutlar için)
    public Task HataLogYazAsync(string kullaniciId, string metin, string hata) =>
        LogYazAsync(kullaniciId, metin, null, null, hata);

    private async Task<(AsistanYaniti Yanit, string? IslemBilgisi)> YanitUretAsync(string kullaniciId, string metin)
    {
        // 1) Sesle eklenmek istenen bir alıcı onay bekliyorsa "evet" / "vazgeç" cevabını burada yakala
        var bekleyenAlici = _banka.BekleyenAlici(kullaniciId);
        if (bekleyenAlici is not null)
        {
            var cevap = OnayCevabiMi(metin);
            var bilgi = JsonSerializer.Serialize(
                new { Islem = Niyetler.AliciEkle, bekleyenAlici.TakmaAd, bekleyenAlici.AdSoyad, bekleyenAlici.Iban },
                JsonAyarlari);

            if (cevap == Niyetler.Onay)
            {
                var sonuc = await _banka.AliciEkleAsync(kullaniciId);
                return (new AsistanYaniti { Niyet = Niyetler.Onay, Mesaj = sonuc.Mesaj }, bilgi);
            }

            if (cevap == Niyetler.Iptal)
            {
                _banka.BekleyenAliciIptalEt(kullaniciId);
                return (new AsistanYaniti { Niyet = Niyetler.Iptal, Mesaj = "Alıcı ekleme iptal edildi." }, bilgi);
            }
            // Onay/iptal değilse normal akışa devam: yeni bir komut olabilir
        }

        // 2) Onay bekleyen bir işlem (transfer ya da kart ödemesi) varsa "evet" / "vazgeç" cevabını burada yakala
        var bekleyen = await _banka.BekleyenSesliIslemAsync(kullaniciId);
        if (bekleyen is not null)
        {
            var cevap = OnayCevabiMi(metin);
            var bilgi = JsonSerializer.Serialize(
                new { IslemId = bekleyen.Id, IslemTuru = bekleyen.IslemTuru.ToString(), bekleyen.Tutar, bekleyen.AliciIban },
                JsonAyarlari);

            if (cevap == Niyetler.Onay)
            {
                var sonuc = bekleyen.IslemTuru == IslemTuru.KartBorcOdeme
                    ? await _banka.KartOdemesiGerceklestirAsync(kullaniciId, bekleyen.Id)
                    : await _banka.TransferGerceklestirAsync(kullaniciId, bekleyen.Id);
                return (new AsistanYaniti { Niyet = Niyetler.Onay, Mesaj = sonuc.Mesaj, IslemId = bekleyen.Id }, bilgi);
            }

            if (cevap == Niyetler.Iptal)
            {
                await _banka.BekleyenIslemIptalEtAsync(kullaniciId, bekleyen.Id);
                return (new AsistanYaniti { Niyet = Niyetler.Iptal, Mesaj = "İşlem iptal edildi.", IslemId = bekleyen.Id }, bilgi);
            }
            // Onay/iptal değilse normal akışa devam: yeni bir komut olabilir
        }

        // 3) Normal akış: Gemini ile niyet çıkarma
        var alicilar = await _banka.AlicilarAsync(kullaniciId);
        var niyet = await _niyetServisi.NiyetCikarAsync(metin, alicilar.Select(a => a.TakmaAd).ToList());
        var niyetBilgisi = JsonSerializer.Serialize(niyet, JsonAyarlari);

        switch (niyet.Niyet)
        {
            case Niyetler.BakiyeSorgula:
            {
                var hesaplar = await _banka.HesaplarAsync(kullaniciId);
                var mesaj = hesaplar.Count == 0
                    ? "Size ait bir hesap bulunamadı."
                    : string.Join(", ", hesaplar.Select(h =>
                          $"{Bicim.HesapTuruAdi(h.HesapTuru)} hesabınızda {Bicim.Para(h.Bakiye, h.ParaBirimi)}")) + " bulunuyor.";
                return (new AsistanYaniti { Niyet = niyet.Niyet, Mesaj = mesaj }, niyetBilgisi);
            }

            case Niyetler.ParaTransferi:
            {
                var kontrol = await _banka.TransferKontrolEtAsync(kullaniciId, niyet.Tutar, niyet.AliciTakmaAd, alicilar);
                if (!kontrol.Basarili)
                    return (new AsistanYaniti { Niyet = niyet.Niyet, Mesaj = kontrol.Mesaj }, niyetBilgisi);

                var t = kontrol.Transfer!;
                var islemId = await _banka.BekleyenTransferKaydetAsync(kullaniciId, t);
                return (new AsistanYaniti
                {
                    Niyet = niyet.Niyet,
                    OnayGerekli = true,
                    BekleyenTransfer = t,
                    IslemId = islemId,
                    Mesaj = $"{t.AliciAdSoyad} kişisine {Bicim.Para(t.Tutar)} gönderilecek. Onaylıyor musunuz?"
                }, niyetBilgisi);
            }

            case Niyetler.KartBorcuSorgula:
            {
                var kart = await _banka.KartAsync(kullaniciId);
                string mesaj;
                if (kart is null)
                    mesaj = "Size ait bir kredi kartı bulunamadı.";
                else
                {
                    // Maskeli numara sesli okunurken anlaşılmaz, son dört hane söylenir
                    var kartAdi = $"Son dört hanesi {kart.MaskeliKartNo[^4..]} olan kartınızın";
                    var limit = $"Kullanılabilir limitiniz {Bicim.Para(kart.Limit - kart.Borc)}.";
                    mesaj = kart.Borc <= 0
                        ? $"{kartAdi} borcu bulunmuyor. {limit}"
                        : $"{kartAdi} borcu {Bicim.Para(kart.Borc)}, son ödeme tarihi " +
                          $"{kart.SonOdemeTarihi.ToString("d MMMM yyyy", Tr)}. {limit}";
                }
                return (new AsistanYaniti { Niyet = niyet.Niyet, Mesaj = mesaj }, niyetBilgisi);
            }

            case Niyetler.KartBorcuOde:
            {
                var kontrol = await _banka.KartOdemeKontrolEtAsync(kullaniciId, niyet.Tutar);
                if (!kontrol.Basarili)
                    return (new AsistanYaniti { Niyet = niyet.Niyet, Mesaj = kontrol.Mesaj }, niyetBilgisi);

                var islemId = await _banka.BekleyenKartOdemesiKaydetAsync(kullaniciId, kontrol);
                return (new AsistanYaniti
                {
                    Niyet = niyet.Niyet,
                    OnayGerekli = true,
                    IslemId = islemId,
                    Mesaj = $"Son dört hanesi {kontrol.MaskeliKartNo[^4..]} olan kartınızın borcuna " +
                            $"vadesiz hesabınızdan {Bicim.Para(kontrol.Tutar)} ödenecek. Onaylıyor musunuz?"
                }, niyetBilgisi);
            }

            case Niyetler.AylikHarcama:
            {
                var (yil, ay, hata) = HarcamaDonemi(niyet.Ay, niyet.Yil);
                if (hata is not null)
                    return (new AsistanYaniti { Niyet = niyet.Niyet, Mesaj = hata }, niyetBilgisi);

                // Yil ve Ay mobilde "Harcama özetini aç" düğmesinin doğru ayı açması için döner
                return (new AsistanYaniti
                {
                    Niyet = niyet.Niyet,
                    Mesaj = await AylikHarcamaMesajiAsync(kullaniciId, yil, ay),
                    Yil = yil,
                    Ay = ay
                }, niyetBilgisi);
            }

            case Niyetler.AliciEkle:
            {
                var kontrol = await _banka.AliciKontrolEtAsync(
                    kullaniciId, SoylenenTakmaAd(metin) ?? niyet.YeniTakmaAd ?? niyet.AliciTakmaAd,
                    niyet.AliciAdSoyad, IbanKalibi.Match(metin) is { Success: true } iban ? iban.Value : niyet.Iban);
                if (!kontrol.Basarili)
                    return (new AsistanYaniti { Niyet = niyet.Niyet, Mesaj = kontrol.Mesaj }, niyetBilgisi);

                var g = kontrol.Girdi!;
                await _banka.BekleyenAliciKaydetAsync(kullaniciId, g);
                return (new AsistanYaniti
                {
                    Niyet = niyet.Niyet,
                    OnayGerekli = true,
                    Mesaj = $"{g.AdSoyad}, {g.TakmaAd} adıyla kayıtlı alıcılarınıza eklenecek. " +
                            $"IBAN: {Bicim.Iban(g.Iban)}. Onaylıyor musunuz?"
                }, niyetBilgisi);
            }

            default:
                return (new AsistanYaniti
                {
                    Niyet = Niyetler.Bilinmiyor,
                    Mesaj = "Bunu anlayamadım. Bakiyenizi, kart borcunuzu ya da aylık harcamanızı sorabilir, " +
                            "kart borcunuzu ödeyebilir, kayıtlı alıcılarınıza para gönderebilir veya yeni alıcı ekleyebilirsiniz."
                }, niyetBilgisi);
        }
    }

    // ay boşsa bu ay; yıl boşsa ayın en son geçtiği yıl ("Ekim'de" ocakta sorulursa geçen yılın ekimi)
    private static (int Yil, int Ay, string? Hata) HarcamaDonemi(int? ay, int? yil)
    {
        var bugun = DateTime.Today;
        var secilenAy = ay is >= 1 and <= 12 ? ay.Value : bugun.Month;
        var secilenYil = yil ?? (secilenAy > bugun.Month ? bugun.Year - 1 : bugun.Year);

        if (secilenYil > bugun.Year || (secilenYil == bugun.Year && secilenAy > bugun.Month))
            return (secilenYil, secilenAy, "Henüz gelmemiş bir ayın harcamasını gösteremem.");
        if (secilenYil < 2000)
            return (secilenYil, secilenAy, "Bu tarih için harcama bilgisi bulunamadı.");

        return (secilenYil, secilenAy, null);
    }

    private async Task<string> AylikHarcamaMesajiAsync(string kullaniciId, int secilenYil, int secilenAy)
    {
        var bugun = DateTime.Today;
        var donem = secilenYil == bugun.Year && secilenAy == bugun.Month
            ? "Bu ay"
            : $"{Tr.DateTimeFormat.GetMonthName(secilenAy)} {secilenYil} ayında";

        var o = await _banka.AylikHarcamaAsync(kullaniciId, secilenYil, secilenAy);
        if (o.TransferSayisi == 0 && o.KartOdemeToplami == 0)
            return $"{donem} hesaplarınızdan harcama yapılmadı.";

        var cumleler = new List<string>();
        if (o.TransferSayisi > 0)
        {
            cumleler.Add($"{donem} {o.TransferSayisi} transferle {Bicim.Para(o.TransferToplami)} gönderdiniz.");
            if (o.EnCokGonderilen is not null)
                cumleler.Add($"En çok para gönderdiğiniz kişi {o.EnCokGonderilen} ({Bicim.Para(o.EnCokGonderilenTutar)}).");
            if (o.KartOdemeToplami > 0)
            {
                cumleler.Add($"Ayrıca kart borcunuza {Bicim.Para(o.KartOdemeToplami)} ödediniz.");
                cumleler.Add($"Toplam harcamanız {Bicim.Para(o.TransferToplami + o.KartOdemeToplami)}.");
            }
        }
        else
        {
            cumleler.Add($"{donem} transfer yapmadınız, kart borcunuza {Bicim.Para(o.KartOdemeToplami)} ödediniz.");
        }
        return string.Join(" ", cumleler);
    }

    // "takma adı iş arkadaşım olsun" -> "İş arkadaşım"; kalıp yoksa null
    private static string? SoylenenTakmaAd(string metin)
    {
        var eslesme = TakmaAdKalibi.Match(metin);
        if (!eslesme.Success)
            return null;

        var ad = eslesme.Groups["ad"].Value.Trim();
        return ad.Length == 0 ? null : char.ToUpper(ad[0], Tr) + ad[1..];
    }

    // "Evet." -> ONAY, "Vazgeç, iptal et" -> IPTAL, diğerleri -> null
    private static string? OnayCevabiMi(string metin)
    {
        var sade = new string(metin.ToLower(Tr).Select(c => char.IsLetter(c) ? c : ' ').ToArray());
        var kelimeler = sade.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (kelimeler.Length == 0 || kelimeler.Length > OnayCevabiEnFazlaKelime)
            return null;

        // "Hayır, onaylamıyorum" gibi durumlarda iptal öncelikli
        if (kelimeler.Any(IptalKelimeleri.Contains))
            return Niyetler.Iptal;
        if (kelimeler.Any(OnayKelimeleri.Contains))
            return Niyetler.Onay;
        return null;
    }

    private async Task LogYazAsync(string kullaniciId, string metin, string? niyet, string? islemBilgisi, string sonuc)
    {
        _db.AsistanLoglari.Add(new AsistanLogu
        {
            KullaniciId = kullaniciId,
            SoylenenMetin = Kirp(metin, 500),
            Niyet = niyet,
            IslemBilgisi = islemBilgisi,
            Sonuc = Kirp(sonuc, 500),
            Tarih = DateTime.Now
        });
        await _db.SaveChangesAsync();
    }

    private static string Kirp(string metin, int uzunluk) =>
        metin.Length <= uzunluk ? metin : metin[..uzunluk];
}
