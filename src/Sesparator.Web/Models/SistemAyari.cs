using Microsoft.EntityFrameworkCore;

namespace Sesparator.Web.Models;

// Yönetici panelinden değiştirilen uygulama ayarları. Tabloda tek satır (Id = 1) bulunur.
public class SistemAyari
{
    public int Id { get; set; }

    [Precision(18, 2)]
    public decimal GunlukSesliLimit { get; set; }
}