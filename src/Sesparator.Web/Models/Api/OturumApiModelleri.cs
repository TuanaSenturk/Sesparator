using System.ComponentModel.DataAnnotations;

namespace Sesparator.Web.Models.Api;

public class GirisIstegi
{
    [Required(ErrorMessage = "E-posta zorunludur.")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta girin.")]
    public string Eposta { get; set; } = string.Empty;

    [Required(ErrorMessage = "Şifre zorunludur.")]
    public string Sifre { get; set; } = string.Empty;
}

public record TokenYaniti(string Token, DateTime BitisZamani, string Ad, string Soyad, IList<string> Roller);