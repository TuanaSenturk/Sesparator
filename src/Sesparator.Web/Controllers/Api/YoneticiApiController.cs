using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sesparator.Web.Models.Api;
using Sesparator.Web.Models.Yonetici;
using Sesparator.Web.Services;

namespace Sesparator.Web.Controllers.Api;

// Mobil yönetici paneli. Sorgular web panelindekilerle aynı (YoneticiSorguServisi).
// Müşteri token'ı 403, token'sız istek 401 alır.
[ApiController]
[Route("api/yonetici")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = "Yonetici")]
[Produces("application/json")]
public class YoneticiApiController : ControllerBase
{
    private readonly YoneticiSorguServisi _sorgu;

    public YoneticiApiController(YoneticiSorguServisi sorgu)
    {
        _sorgu = sorgu;
    }

    // GET: /api/yonetici/ozet
    [HttpGet("ozet")]
    public async Task<ActionResult<YoneticiOzetDto>> Ozet()
    {
        var o = await _sorgu.OzetAsync();
        return new YoneticiOzetDto(o.MusteriSayisi, o.BugunkuIslemSayisi, o.BugunkuSesliIslemSayisi,
            o.BekleyenIslemSayisi, o.BugunkuAnlasilamayanSayisi);
    }

    // GET: /api/yonetici/kullanicilar?arama=koç
    [HttpGet("kullanicilar")]
    public async Task<ActionResult<List<YoneticiKullaniciDto>>> Kullanicilar(string? arama) =>
        (await _sorgu.KullanicilarAsync(arama)).Select(YoneticiKullaniciDto.Olustur).ToList();

    // GET: /api/yonetici/kullanicilar/{id}   (müşteri + hesapları + son 20 işlemi)
    [HttpGet("kullanicilar/{id}")]
    public async Task<ActionResult<YoneticiKullaniciDetayDto>> KullaniciDetay(string id)
    {
        var d = await _sorgu.KullaniciDetayAsync(id);
        if (d is null)
            return NotFound(new { mesaj = "Müşteri bulunamadı." });

        return new YoneticiKullaniciDetayDto(
            YoneticiKullaniciDto.Olustur(d.Kullanici),
            d.Hesaplar.Select(h => new HesapDto(h.Id, h.Iban, h.HesapTuru.ToString(), h.ParaBirimi, h.Bakiye)).ToList(),
            d.SonIslemler.Select(YoneticiIslemDto.Olustur).ToList());
    }

    // GET: /api/yonetici/islemler?baslangicTarihi=2026-12-01&kanal=Ses&durum=Tamamlandi&tur=GidenTransfer&sayfa=1
    [HttpGet("islemler")]
    public async Task<ActionResult<SayfaliYanit<YoneticiIslemDto>>> Islemler([FromQuery] IslemFiltresi filtre)
    {
        var m = await _sorgu.IslemlerAsync(filtre);
        return new SayfaliYanit<YoneticiIslemDto>(
            m.Islemler.Select(YoneticiIslemDto.Olustur).ToList(), m.ToplamKayit, m.ToplamSayfa, m.Filtre.Sayfa);
    }

    // GET: /api/yonetici/konusmalar?sadeceAnlasilamayan=true&arama=anne&sayfa=1
    [HttpGet("konusmalar")]
    public async Task<ActionResult<SayfaliYanit<YoneticiKonusmaDto>>> Konusmalar([FromQuery] KonusmaFiltresi filtre)
    {
        var m = await _sorgu.KonusmalarAsync(filtre);
        return new SayfaliYanit<YoneticiKonusmaDto>(
            m.Konusmalar.Select(YoneticiKonusmaDto.Olustur).ToList(), m.ToplamKayit, m.ToplamSayfa, m.Filtre.Sayfa);
    }

    // GET: /api/yonetici/anlasilamayan-komutlar   (aynı cümleler gruplanır, en sık olan başta)
    [HttpGet("anlasilamayan-komutlar")]
    public async Task<ActionResult<List<AnlasilamayanKomutSatiri>>> AnlasilamayanKomutlar() =>
        await _sorgu.AnlasilamayanKomutlarAsync();

    // GET: /api/yonetici/ayarlar/limit
    [HttpGet("ayarlar/limit")]
    public async Task<ActionResult<LimitYaniti>> Limit() =>
        new LimitYaniti(await _sorgu.GunlukSesliLimitAsync());

    // PUT: /api/yonetici/ayarlar/limit   { "gunlukSesliLimit": 10000 }
    // Kural web formuyla aynı (LimitAyariModeli: 1 - 1.000.000 TL); geçersizse [ApiController] 400 döner
    [HttpPut("ayarlar/limit")]
    public async Task<ActionResult<LimitYaniti>> LimitKaydet(LimitAyariModeli model)
    {
        await _sorgu.GunlukSesliLimitKaydetAsync(model.GunlukSesliLimit);
        return new LimitYaniti(model.GunlukSesliLimit,
            $"Günlük sesli işlem limiti {Helpers.Bicim.Para(model.GunlukSesliLimit)} olarak kaydedildi.");
    }
}
