using System.ComponentModel.DataAnnotations;
using Sesparator.Web.Models;

namespace Sesparator.Web.Models.Api;

// Gemini'nin seçebileceği niyetler
public static class Niyetler
{
    public const string BakiyeSorgula = "BAKIYE_SORGULA";
    public const string ParaTransferi = "PARA_TRANSFERI";
    public const string KartBorcuSorgula = "KART_BORCU_SORGULA";
    public const string KartBorcuOde = "KART_BORCU_ODE";
    public const string AylikHarcama = "AYLIK_HARCAMA";
    public const string AliciEkle = "ALICI_EKLE";
    public const string Bilinmiyor = "BILINMIYOR";

    public static readonly string[] Tumu =
        [BakiyeSorgula, ParaTransferi, KartBorcuSorgula, KartBorcuOde, AylikHarcama, AliciEkle, Bilinmiyor];

    // Onay/iptal cevapları Gemini'ye gitmeden sunucuda yakalanır (AsistanServisi).
    // Bu yüzden Tumu dizisinde YOK: Tumu, Gemini'ye izin verilen niyet listesi olarak gidiyor.
    public const string Onay = "ONAY";
    public const string Iptal = "IPTAL";
}

// İstemci -> sunucu   JSON: { "metin": "Anneme 500 lira gönder" }
public class AsistanIstegi
{
    //SeseCevirIstegi sınıfıyla aynı kural
    [Required(ErrorMessage = "Mesaj boş olamaz.")]
    [MaxLength(1000, ErrorMessage = "Mesaj en fazla 1000 karakter olabilir.")]
    public string Metin { get; set; } = string.Empty;
}

// Gemini'nin cevabı
public class NiyetSonucu
{
    public string Niyet { get; set; } = Niyetler.Bilinmiyor;
    public decimal? Tutar { get; set; }
    public string? AliciTakmaAd { get; set; }

    // AYLIK_HARCAMA: "Ekim'de ne kadar harcadım?" -> Ay = 10. "Bu ay" ise ikisi de boş gelir.
    public int? Ay { get; set; }
    public int? Yil { get; set; }

    // ALICI_EKLE: yeni alıcının takma adı, adı soyadı ve IBAN'ı.
    // Takma ad AliciTakmaAd'a yazılmaz: o alan "listede olmalı" kuralına bağlı, Gemini yeni adı boş bırakıyordu.
    public string? YeniTakmaAd { get; set; }
    public string? AliciAdSoyad { get; set; }
    public string? Iban { get; set; }
}

// Aylık harcama özeti: giden transferler ve kart borcu ödemeleri ayrı tutulur
public class AylikHarcamaOzeti
{
    public int TransferSayisi { get; init; }
    public decimal TransferToplami { get; init; }
    public decimal KartOdemeToplami { get; init; }

    // En çok para gönderilen kayıtlı alıcı (yoksa null)
    public string? EnCokGonderilen { get; init; }
    public decimal EnCokGonderilenTutar { get; init; }

    // Harcama sayılan işlemler, en yenisi başta (mobil harcama ekranındaki liste)
    public List<Islem> Islemler { get; init; } = [];
}

// Sesle eklenmek istenen alıcının kontrol sonucu: ya hata mesajı ya da eklenmeye hazır girdi
public class AliciKontrolSonucu
{
    public bool Basarili { get; init; }
    public string Mesaj { get; init; } = string.Empty;
    public KayitliAliciGirdisi? Girdi { get; init; }

    public static AliciKontrolSonucu Hata(string mesaj) => new() { Basarili = false, Mesaj = mesaj };
    public static AliciKontrolSonucu Tamam(KayitliAliciGirdisi girdi) => new() { Basarili = true, Girdi = girdi };
}

// Onay bekleyen transfer ( onay akışı bunu kullanacak)
public class BekleyenTransfer
{
    public int HesapId { get; set; }
    public int KayitliAliciId { get; set; }
    public string AliciAdSoyad { get; set; } = string.Empty;
    public string AliciIban { get; set; } = string.Empty;
    public decimal Tutar { get; set; }
}

// Kontrolün sonucu: ya hata mesajı ya da hazır transfer
public class TransferKontrolSonucu
{
    public bool Basarili { get; init; }
    public string Mesaj { get; init; } = string.Empty;
    public BekleyenTransfer? Transfer { get; init; }

    public static TransferKontrolSonucu Hata(string mesaj) => new() { Basarili = false, Mesaj = mesaj };
    public static TransferKontrolSonucu Tamam(BekleyenTransfer t) => new() { Basarili = true, Transfer = t };
}

// Kart borcu ödemesinin kontrol sonucu: ya hata mesajı ya da ödenecek tutar ve kaynağı
public class KartOdemeKontrolSonucu
{
    public bool Basarili { get; init; }
    public string Mesaj { get; init; } = string.Empty;
    public int HesapId { get; init; }
    public string MaskeliKartNo { get; init; } = string.Empty;
    public decimal Tutar { get; init; }

    public static KartOdemeKontrolSonucu Hata(string mesaj) => new() { Basarili = false, Mesaj = mesaj };
}

// Onaylanan transferin (ya da kart borcu ödemesinin) gerçekleştirilme sonucu
public class TransferSonucu
{
    public bool Basarili { get; init; }
    public string Mesaj { get; init; } = string.Empty;
}

// Sunucu -> istemci
public class AsistanYaniti
{
    public string Mesaj { get; set; } = string.Empty;
    public string Niyet { get; set; } = string.Empty;
    public bool OnayGerekli { get; set; }
    public BekleyenTransfer? BekleyenTransfer { get; set; }

    // Onay bekleyen işlemin Islemler tablosundaki Id'si (mobil, bekleyen işlemi göstermek için kullanabilir)
    public int? IslemId { get; set; }

    // Sadece AYLIK_HARCAMA yanıtında dolu: cevabın ait olduğu ay
    public int? Yil { get; set; }
    public int? Ay { get; set; }
}