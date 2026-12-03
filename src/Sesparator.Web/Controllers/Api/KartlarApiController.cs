using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Sesparator.Web.Models;
using Sesparator.Web.Models.Api;
using Sesparator.Web.Services;

namespace Sesparator.Web.Controllers.Api;

// Mobil Kartlarım ekranı için. Borç ödeme şimdilik sesli asistan üzerinden yapılır.
[ApiController]
[Route("api/kartlar")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = "Musteri")]
[Produces("application/json")]
public class KartlarApiController : ControllerBase
{
    private readonly BankaIslemServisi _banka;
    private readonly UserManager<Kullanici> _kullaniciYoneticisi;

    public KartlarApiController(BankaIslemServisi banka, UserManager<Kullanici> kullaniciYoneticisi)
    {
        _banka = banka;
        _kullaniciYoneticisi = kullaniciYoneticisi;
    }

    // GET: /api/kartlar
    [HttpGet]
    public async Task<ActionResult<List<KartDto>>> Listele()
    {
        var kartlar = await _banka.KartlarAsync(_kullaniciYoneticisi.GetUserId(User)!);
        return kartlar
            .Select(k => new KartDto(k.Id, k.MaskeliKartNo, k.Limit, k.Borc, k.Limit - k.Borc, k.SonOdemeTarihi))
            .ToList();
    }
}
