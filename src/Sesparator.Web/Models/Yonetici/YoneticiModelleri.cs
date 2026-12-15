using Sesparator.Web.Models.Api;
using System.ComponentModel.DataAnnotations;

namespace Sesparator.Web.Models.Yonetici;

// Panel ana sayfasındaki özet kartları
public class YoneticiOzetModeli
{
    public int MusteriSayisi { get; init; }
    public int BugunkuIslemSayisi { get; init; }
    public int BugunkuSesliIslemSayisi { get; init; }
    public int BekleyenIslemSayisi { get; init; }
    public int BugunkuAnlasilamayanSayisi { get; init; }

    // Kartların altındaki tablolar
    public List<IslemSatiri> SonIslemler { get; init; } = [];
    public List<AnlasilamayanKomutSatiri> SikAnlasilamayanlar { get; init; } = [];
}

// Kullanıcılar listesindeki bir satır
public class KullaniciSatiri
{
    public string Id { get; init; } = "";
    public string AdSoyad { get; init; } = "";
    public string Eposta { get; init; } = "";
    public int HesapSayisi { get; init; }
    public decimal ToplamBakiye { get; init; }   // TRY hesapların toplamı
    public DateTimeOffset? KilitBitisi { get; init; }
}

public class KullaniciListesiModeli
{
    public string? Arama { get; init; }
    public List<KullaniciSatiri> Kullanicilar { get; init; } = [];
}

public class KullaniciDetayModeli
{
    public KullaniciSatiri Kullanici { get; init; } = new();
    public List<Hesap> Hesaplar { get; init; } = [];
    public List<IslemSatiri> SonIslemler { get; init; } = [];
}

// İşlem izleme sayfasındaki filtreler (GET formundan gelir, boş olanlar uygulanmaz)
public class IslemFiltresi
{
    public DateTime? BaslangicTarihi { get; set; }
    public DateTime? BitisTarihi { get; set; }
    public IslemKanali? Kanal { get; set; }
    public IslemDurumu? Durum { get; set; }
    public IslemTuru? Tur { get; set; }
    public int Sayfa { get; set; } = 1;

    // Sayfa linkleri filtreleri kaybetmesin
    public Dictionary<string, string> RotaDegerleri(int sayfa)
    {
        var degerler = new Dictionary<string, string> { [nameof(Sayfa)] = sayfa.ToString() };
        if (BaslangicTarihi is { } bas) degerler[nameof(BaslangicTarihi)] = bas.ToString("yyyy-MM-dd");
        if (BitisTarihi is { } bit) degerler[nameof(BitisTarihi)] = bit.ToString("yyyy-MM-dd");
        if (Kanal is { } kanal) degerler[nameof(Kanal)] = kanal.ToString();
        if (Durum is { } durum) degerler[nameof(Durum)] = durum.ToString();
        if (Tur is { } tur) degerler[nameof(Tur)] = tur.ToString();
        return degerler;
    }
}

// Yönetici tablolarında bir işlem (sadece gereken alanlar çekilir)
public class IslemSatiri
{
    public int Id { get; init; }
    public DateTime Tarih { get; init; }
    public string MusteriId { get; init; } = "";
    public string MusteriAdSoyad { get; init; } = "";
    public string HesapIban { get; init; } = "";
    public string ParaBirimi { get; init; } = "TRY";
    public IslemTuru IslemTuru { get; init; }
    public IslemKanali Kanal { get; init; }
    public IslemDurumu Durum { get; init; }
    public decimal Tutar { get; init; }
    public string? Aciklama { get; init; }
}

public class IslemIzlemeModeli
{
    public IslemFiltresi Filtre { get; init; } = new();
    public List<IslemSatiri> Islemler { get; init; } = [];
    public int ToplamKayit { get; init; }
    public int ToplamSayfa { get; init; }
}

// Konuşma kayıtları sayfasındaki filtreler (GET formundan gelir, boş olanlar uygulanmaz)
public class KonusmaFiltresi
{
    public DateTime? BaslangicTarihi { get; set; }
    public DateTime? BitisTarihi { get; set; }
    [StringLength(50)]    // AsistanLogu.Niyet sütunuyla aynı
    public string? Niyet { get; set; }
    public bool SadeceAnlasilamayan { get; set; }

    // 500: AsistanLogu.SoylenenMetin sütunuyla aynı. Anlaşılamayan komutlar sayfası cümlenin tamamını buraya koyuyor.
    [StringLength(500, ErrorMessage = "Arama metni en fazla 500 karakter olabilir.")]
    public string? Arama { get; set; }
    public int Sayfa { get; set; } = 1;

    // Sayfa linkleri filtreleri kaybetmesin
    public Dictionary<string, string> RotaDegerleri(int sayfa)
    {
        var degerler = new Dictionary<string, string> { [nameof(Sayfa)] = sayfa.ToString() };
        if (BaslangicTarihi is { } bas) degerler[nameof(BaslangicTarihi)] = bas.ToString("yyyy-MM-dd");
        if (BitisTarihi is { } bit) degerler[nameof(BitisTarihi)] = bit.ToString("yyyy-MM-dd");
        if (!string.IsNullOrWhiteSpace(Niyet)) degerler[nameof(Niyet)] = Niyet;
        if (SadeceAnlasilamayan) degerler[nameof(SadeceAnlasilamayan)] = "true";
        if (!string.IsNullOrWhiteSpace(Arama)) degerler[nameof(Arama)] = Arama;
        return degerler;
    }
}

// Konuşma kayıtları tablosunda bir satır
public class KonusmaSatiri
{
    public int Id { get; init; }
    public DateTime Tarih { get; init; }
    public string MusteriId { get; init; } = "";
    public string MusteriAdSoyad { get; init; } = "";
    public string SoylenenMetin { get; init; } = "";
    public string? Niyet { get; init; }
    public string? IslemBilgisi { get; init; }
    public string? Sonuc { get; init; }

    // Niyet boşsa Gemini/servis hata vermiştir; BILINMIYOR ise model cümleyi anlamamıştır
    public bool HataMi => Niyet is null;
    public bool AnlasilamadiMi => Niyet is null || Niyet == Niyetler.Bilinmiyor;
}

public class KonusmaKaydiModeli
{
    public KonusmaFiltresi Filtre { get; init; } = new();
    public List<KonusmaSatiri> Konusmalar { get; init; } = [];
    public int ToplamKayit { get; init; }
    public int ToplamSayfa { get; init; }
}

// Anlaşılamayan komutlar: aynı cümle kaç kez söylenmiş
public class AnlasilamayanKomutSatiri
{
    public string Metin { get; init; } = "";
    public int Sayi { get; init; }
    public int HataSayisi { get; init; }
    public DateTime SonTarih { get; init; }
}
// Ayarlar sayfasındaki limit formu (tam TL)
public class LimitAyariModeli
{
    [Display(Name = "Günlük sesli işlem limiti (TL)")]
    [Range(1, 1_000_000, ErrorMessage = "Limit 1 ile 1.000.000 TL arasında olmalı.")]
    public int GunlukSesliLimit { get; set; }
}