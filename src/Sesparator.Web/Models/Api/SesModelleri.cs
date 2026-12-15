using System.ComponentModel.DataAnnotations;

namespace Sesparator.Web.Models.Api;

public class SeseCevirIstegi
{
    [Required(ErrorMessage = "Seslendirilecek metin boş olamaz.")]
    [MaxLength(1000, ErrorMessage = "Metin en fazla 1000 karakter olabilir.")]
    public string Metin { get; set; } = string.Empty;
}

// JSON'da: { "metin": "..." }
public record MetinYaniti(string Metin);
