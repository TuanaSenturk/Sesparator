using System.ComponentModel.DataAnnotations;

namespace Sesparator.Web.Models.Api;

public class TransferGirdisi
{
    // int hiç boş gelmez (gönderilmezse 0 olur); [Required] bu yüzden işe yaramıyordu
    [Range(1, int.MaxValue, ErrorMessage = "Alıcı seçin.")]
    public int KayitliAliciId { get; set; }

    [Range(0.01, 1_000_000, ErrorMessage = "Geçerli bir tutar girin.")]
    public decimal Tutar { get; set; }

    [StringLength(100, ErrorMessage = "Açıklama en fazla 100 karakter olabilir.")]
    public string? Aciklama { get; set; }
}

public class TransferYaniti
{
    public string Mesaj { get; set; } = "";
}