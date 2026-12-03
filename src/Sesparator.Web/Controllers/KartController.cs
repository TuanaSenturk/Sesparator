using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Sesparator.Web.Models;
using Sesparator.Web.Services;

namespace Sesparator.Web.Controllers;

[Authorize(Roles = "Musteri")]
public class KartController : Controller
{
    private readonly BankaIslemServisi _banka;
    private readonly UserManager<Kullanici> _kullaniciYoneticisi;

    public KartController(BankaIslemServisi banka, UserManager<Kullanici> kullaniciYoneticisi)
    {
        _banka = banka;
        _kullaniciYoneticisi = kullaniciYoneticisi;
    }

    // GET: /Kart
    public async Task<IActionResult> Index() =>
        View(await _banka.KartlarAsync(_kullaniciYoneticisi.GetUserId(User)!));
}
