using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Sesparator.Web.Models;
using Sesparator.Web.Models.Api;
using Sesparator.Web.Services;

namespace Sesparator.Web.Controllers.Api;

// Mobil Aylık Harcama ekranı için. Sesli asistandaki "Bu ay ne kadar harcadım?" ile aynı hesabı kullanır.
[ApiController]
[Route("api/harcamalar")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = "Musteri")]
[Produces("application/json")]
public class HarcamalarApiController : ControllerBase
{
    private readonly BankaIslemServisi _banka;
    private readonly UserManager<Kullanici> _kullaniciYoneticisi;

    public HarcamalarApiController(BankaIslemServisi banka, UserManager<Kullanici> kullaniciYoneticisi)
    {
        _banka = banka;
        _kullaniciYoneticisi = kullaniciYoneticisi;
    }

    // GET: /api/harcamalar?yil=2026&ay=10   (yıl ve ay yazılmazsa bu ay)
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<HarcamaOzetiDto>> Getir(int? yil, int? ay)
    {
        var bugun = DateTime.Today;
        var secilenYil = yil ?? bugun.Year;
        var secilenAy = ay ?? bugun.Month;

        if (secilenAy is < 1 or > 12 || secilenYil < 2000)
            return BadRequest(new { mesaj = "Geçersiz tarih." });
        if (secilenYil > bugun.Year || (secilenYil == bugun.Year && secilenAy > bugun.Month))
            return BadRequest(new { mesaj = "Henüz gelmemiş bir ayın harcaması gösterilemez." });

        var o = await _banka.AylikHarcamaAsync(_kullaniciYoneticisi.GetUserId(User)!, secilenYil, secilenAy);

        return new HarcamaOzetiDto(
            secilenYil,
            secilenAy,
            o.TransferSayisi,
            o.TransferToplami,
            o.KartOdemeToplami,
            o.TransferToplami + o.KartOdemeToplami,
            o.EnCokGonderilen,
            o.EnCokGonderilenTutar,
            o.Islemler.Select(IslemDto.Olustur).ToList());
    }
}
