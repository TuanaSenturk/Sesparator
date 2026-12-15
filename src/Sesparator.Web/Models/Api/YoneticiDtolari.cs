using Sesparator.Web.Helpers;
using Sesparator.Web.Models.Yonetici;

namespace Sesparator.Web.Models.Api;

// Mobil yönetici paneli (GET /api/yonetici/...) için DTO'lar.
// Enum'lar metin olarak gider ("GidenTransfer", "Ses", "Tamamlandi"); alan adları JSON'da camelCase olur.

// Sayfalı listelerin ortak kalıbı: { kayitlar, toplamKayit, toplamSayfa, sayfa }
public record SayfaliYanit<T>(List<T> Kayitlar, int ToplamKayit, int ToplamSayfa, int Sayfa);

// Yönetici tablolarındaki bir işlem
public record YoneticiIslemDto(
    int Id,
    DateTime Tarih,
    string MusteriId,
    string MusteriAdSoyad,
    string HesapIban,
    string ParaBirimi,
    string IslemTuru,
    string Kanal,
    string Durum,
    decimal Tutar,
    string? Aciklama)
{
    public static YoneticiIslemDto Olustur(IslemSatiri i) =>
        new(i.Id, i.Tarih, i.MusteriId, i.MusteriAdSoyad, i.HesapIban, i.ParaBirimi,
            i.IslemTuru.ToString(), i.Kanal.ToString(), i.Durum.ToString(), i.Tutar, i.Aciklama);
}

// Müşteri listesindeki bir satır. durum: web'deki rozetle aynı — "Kilitli", "GeciciKilit" ya da "Aktif"
public record YoneticiKullaniciDto(
    string Id,
    string AdSoyad,
    string Eposta,
    int HesapSayisi,
    decimal ToplamBakiye,
    string Durum)
{
    public static YoneticiKullaniciDto Olustur(KullaniciSatiri k) =>
        new(k.Id, k.AdSoyad, k.Eposta, k.HesapSayisi, k.ToplamBakiye, KilitDurumu(k.KilitBitisi));

    private static string KilitDurumu(DateTimeOffset? kilitBitisi) =>
        KilitYardimcisi.YoneticiKilidiMi(kilitBitisi) ? "Kilitli"
        : kilitBitisi > DateTimeOffset.UtcNow ? "GeciciKilit"
        : "Aktif";
}

public record YoneticiKullaniciDetayDto(
    YoneticiKullaniciDto Kullanici,
    List<HesapDto> Hesaplar,
    List<YoneticiIslemDto> SonIslemler);

public record YoneticiOzetDto(
    int MusteriSayisi,
    int BugunkuIslemSayisi,
    int BugunkuSesliIslemSayisi,
    int BekleyenIslemSayisi,
    int BugunkuAnlasilamayanSayisi);

// Konuşma kayıtlarındaki bir satır. anlasilamadiMi: Gemini anlamadı ya da hata verdi
public record YoneticiKonusmaDto(
    int Id,
    DateTime Tarih,
    string MusteriId,
    string MusteriAdSoyad,
    string SoylenenMetin,
    string? Niyet,
    string? IslemBilgisi,
    string? Sonuc,
    bool AnlasilamadiMi)
{
    public static YoneticiKonusmaDto Olustur(KonusmaSatiri k) =>
        new(k.Id, k.Tarih, k.MusteriId, k.MusteriAdSoyad, k.SoylenenMetin,
            k.Niyet, k.IslemBilgisi, k.Sonuc, k.AnlasilamadiMi);
}

public record LimitYaniti(int GunlukSesliLimit, string? Mesaj = null);
