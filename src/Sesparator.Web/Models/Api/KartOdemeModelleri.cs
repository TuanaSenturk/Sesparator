using System.ComponentModel.DataAnnotations;

namespace Sesparator.Web.Models.Api;

// POST /api/kartlar/odeme gövdesi
public class KartOdemeGirdisi
{
    [Range(0.01, 1_000_000, ErrorMessage = "Geçerli bir tutar girin.")]
    public decimal Tutar { get; set; }
}

public class KartOdemeYaniti
{
    public string Mesaj { get; set; } = "";
}
