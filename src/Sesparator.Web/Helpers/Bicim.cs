using System.Globalization;
using Sesparator.Web.Models;
using Sesparator.Web.Models.Api;

namespace Sesparator.Web.Helpers;

public static class Bicim
{
    private static readonly CultureInfo Tr = new("tr-TR");

    // TR820099902999000101813166 -> TR82 0099 9029 9900 0101 8131 66
    public static string Iban(string iban) =>
        string.Join(" ", iban.Chunk(4).Select(p => new string(p)));

    // 71900 -> 71.900,00 TL
    public static string Para(decimal tutar, string paraBirimi = "TRY") =>
        tutar.ToString("N2", Tr) + (paraBirimi == "TRY" ? " TL" : " " + paraBirimi);

    public static string HesapTuruAdi(HesapTuru tur) => tur switch
    {
        HesapTuru.Vadesiz => "Vadesiz",
        HesapTuru.Vadeli => "Vadeli",
        _ => tur.ToString()
    };

    public static string IslemTuruAdi(IslemTuru tur) => tur switch
    {
        IslemTuru.GidenTransfer => "Giden transfer",
        IslemTuru.GelenTransfer => "Gelen transfer",
        IslemTuru.KartBorcOdeme => "Kart borcu ödeme",
        _ => tur.ToString()
    };

    public static string DurumAdi(IslemDurumu durum) => durum switch
    {
        IslemDurumu.Beklemede => "Beklemede",
        IslemDurumu.Tamamlandi => "Tamamlandı",
        IslemDurumu.IptalEdildi => "İptal edildi",
        IslemDurumu.Basarisiz => "Başarısız",
        _ => durum.ToString()
    };

    public static string KanalAdi(IslemKanali kanal) => kanal switch
    {
        IslemKanali.Web => "Web",
        IslemKanali.Ses => "Sesli asistan",
        _ => kanal.ToString()
    };

        // "KART_BORCU_ODE" -> "Kart borcu ödeme". Niyet boşsa Gemini/servis hata vermiştir.
    public static string NiyetAdi(string? niyet) => niyet switch
    {
        null => "Hata",
        Niyetler.BakiyeSorgula => "Bakiye sorgulama",
        Niyetler.ParaTransferi => "Para transferi",
        Niyetler.KartBorcuSorgula => "Kart borcu sorgulama",
        Niyetler.KartBorcuOde => "Kart borcu ödeme",
        Niyetler.AylikHarcama => "Aylık harcama",
        Niyetler.AliciEkle => "Alıcı ekleme",
        Niyetler.Onay => "Onay",
        Niyetler.Iptal => "İptal",
        Niyetler.Bilinmiyor => "Anlaşılamadı",
        _ => niyet
    };

    // Konuşma kayıtlarındaki rozet rengi (Bootstrap sınıfı)
    public static string NiyetRengi(string? niyet) => niyet switch
    {
        null => "bg-danger",
        Niyetler.Bilinmiyor => "bg-warning text-dark",
        Niyetler.Onay => "bg-success",
        Niyetler.Iptal => "bg-secondary",
        _ => "bg-primary"
    };

    // Rozet renkleri (Bootstrap sınıfı); renkleri sesparator.css belirler
    public static string KanalRengi(IslemKanali kanal) =>
        kanal == IslemKanali.Ses ? "bg-success" : "bg-primary";

    public static string DurumRengi(IslemDurumu durum) => durum switch
    {
        IslemDurumu.Tamamlandi => "bg-success",
        IslemDurumu.Beklemede => "bg-warning text-dark",
        IslemDurumu.Basarisiz => "bg-danger",
        _ => "bg-secondary"   // İptal edildi
    };

    // İptal edilen ve onay bekleyen işlemler bakiyeyi etkilemez: gri ve işaretsiz gösterilir
    private static bool NotrMu(IslemDurumu durum) =>
        durum is IslemDurumu.IptalEdildi or IslemDurumu.Beklemede;

    // Gelen yeşil, giden kırmızı, nötr gri (Bootstrap sınıfı)
    public static string TutarRengi(IslemTuru tur, IslemDurumu durum) =>
        NotrMu(durum) ? "text-muted" : tur == IslemTuru.GelenTransfer ? "text-success" : "text-danger";

    public static string TutarIsareti(IslemTuru tur, IslemDurumu durum) =>
        NotrMu(durum) ? "" : tur == IslemTuru.GelenTransfer ? "+" : "-";
}