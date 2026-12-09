using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Sesparator.Web.Models;
using Sesparator.Web.Models.Api;
using Sesparator.Web.Services;

namespace Sesparator.Web.Controllers.Api;

// Mobil Kartlarım ekranı ve borç ödeme formu için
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

    // POST: /api/kartlar/odeme  { "tutar": 500 }
    // Vadesiz hesaptan kart borcuna ödeme. Kurallar asistanla aynı: borçtan fazla ve bakiyeden fazla ödenemez.
    [HttpPost("odeme")]
    public async Task<ActionResult<KartOdemeYaniti>> BorcOde(KartOdemeGirdisi girdi)
    {
        var kullaniciId = _kullaniciYoneticisi.GetUserId(User)!;

        var kontrol = await _banka.KartOdemeKontrolEtAsync(kullaniciId, girdi.Tutar);
        if (!kontrol.Basarili)
            return BadRequest(new { mesaj = kontrol.Mesaj });

        var islemId = await _banka.FormKartOdemesiKaydetAsync(kontrol);
        var sonuc = await _banka.KartOdemesiGerceklestirAsync(kullaniciId, islemId);
        if (!sonuc.Basarili)
            return BadRequest(new { mesaj = sonuc.Mesaj });

        return Ok(new KartOdemeYaniti { Mesaj = sonuc.Mesaj });
    }
}
