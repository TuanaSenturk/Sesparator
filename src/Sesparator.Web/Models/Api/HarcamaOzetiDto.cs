namespace Sesparator.Web.Models.Api;

// GET /api/harcamalar cevabı (mobil Aylık Harcama ekranı)
// JSON: yil, ay, transferSayisi, transferToplami, kartOdemeToplami, toplam, enCokGonderilen, enCokGonderilenTutar, islemler
public record HarcamaOzetiDto(
    int Yil,
    int Ay,
    int TransferSayisi,
    decimal TransferToplami,
    decimal KartOdemeToplami,
    decimal Toplam,
    string? EnCokGonderilen,
    decimal EnCokGonderilenTutar,
    List<IslemDto> Islemler);
