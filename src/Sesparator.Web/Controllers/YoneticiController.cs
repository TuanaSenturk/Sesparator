using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Sesparator.Web.Helpers;
using Sesparator.Web.Models;
using Sesparator.Web.Models.Yonetici;
using Sesparator.Web.Services;

namespace Sesparator.Web.Controllers;

// Yönetici paneli: kullanıcı yönetimi, işlem izleme ve asistan konuşma kayıtları.
// Sınıfın tamamı rol ile korunur; müşteri adresi elle yazsa bile ErisimEngellendi sayfasına düşer.
// Sorgular YoneticiSorguServisi'nde; mobil yönetici API'si de aynı servisi kullanır.
[Authorize(Roles = "Yonetici")]
public class YoneticiController : Controller
{
    private const string MusteriRolu = "Musteri";

    private readonly YoneticiSorguServisi _sorgu;
    private readonly UserManager<Kullanici> _kullaniciYoneticisi;

    public YoneticiController(YoneticiSorguServisi sorgu, UserManager<Kullanici> kullaniciYoneticisi)
    {
        _sorgu = sorgu;
        _kullaniciYoneticisi = kullaniciYoneticisi;
    }

    // GET: /Yonetici
    public async Task<IActionResult> Index() => View(await _sorgu.OzetAsync());

    // GET: /Yonetici/Kullanicilar?arama=koç
    public async Task<IActionResult> Kullanicilar(string? arama) =>
        View(new KullaniciListesiModeli { Arama = arama, Kullanicilar = await _sorgu.KullanicilarAsync(arama) });

    // GET: /Yonetici/KullaniciDetay/{id}
    public async Task<IActionResult> KullaniciDetay(string id)
    {
        // Müşteri değilse (ör. yönetici Id'si) 404
        var detay = await _sorgu.KullaniciDetayAsync(id);
        return detay is null ? NotFound() : View(detay);
    }

    // POST: /Yonetici/Kilitle/{id}
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Kilitle(string id, string? donusAdresi)
    {
        var hedef = await DegistirilebilirMusteriAsync(id);
        if (hedef is null)
        {
            TempData["Hata"] = "Bu kullanıcı kilitlenemez.";
            return Geri(donusAdresi);
        }

        await _kullaniciYoneticisi.SetLockoutEnabledAsync(hedef, true);
        await _kullaniciYoneticisi.SetLockoutEndDateAsync(hedef, KilitYardimcisi.YoneticiKilidiBitisi());
        // Güvenlik damgası değişince açık web oturumu en geç 1 dakikada düşer (Program.cs: ValidationInterval)
        await _kullaniciYoneticisi.UpdateSecurityStampAsync(hedef);

        TempData["Mesaj"] = $"{hedef.Ad} {hedef.Soyad} kilitlendi.";
        return Geri(donusAdresi);
    }

    // POST: /Yonetici/KilidiAc/{id}
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> KilidiAc(string id, string? donusAdresi)
    {
        var hedef = await DegistirilebilirMusteriAsync(id);
        if (hedef is null)
        {
            TempData["Hata"] = "Bu kullanıcının kilidi açılamaz.";
            return Geri(donusAdresi);
        }

        await _kullaniciYoneticisi.SetLockoutEndDateAsync(hedef, null);
        await _kullaniciYoneticisi.ResetAccessFailedCountAsync(hedef);

        TempData["Mesaj"] = $"{hedef.Ad} {hedef.Soyad} kullanıcısının kilidi açıldı.";
        return Geri(donusAdresi);
    }

    // GET: /Yonetici/Islemler?Kanal=Ses&Durum=IptalEdildi&Sayfa=2
    public async Task<IActionResult> Islemler([FromQuery] IslemFiltresi filtre) =>
        View(await _sorgu.IslemlerAsync(filtre));

    // GET: /Yonetici/Konusmalar?SadeceAnlasilamayan=true&Sayfa=2
    public async Task<IActionResult> Konusmalar([FromQuery] KonusmaFiltresi filtre) =>
        View(await _sorgu.KonusmalarAsync(filtre));

    // GET: /Yonetici/AnlasilamayanKomutlar
    // Aynı cümleler gruplanır; en sık anlaşılamayan komut en üstte
    public async Task<IActionResult> AnlasilamayanKomutlar() =>
        View(await _sorgu.AnlasilamayanKomutlarAsync());

    // GET: /Yonetici/Ayarlar
    public async Task<IActionResult> Ayarlar() =>
        View(new LimitAyariModeli { GunlukSesliLimit = await _sorgu.GunlukSesliLimitAsync() });

    // POST: /Yonetici/Ayarlar
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Ayarlar(LimitAyariModeli model)
    {
        if (!ModelState.IsValid)
            return View(model);

        await _sorgu.GunlukSesliLimitKaydetAsync(model.GunlukSesliLimit);

        TempData["Mesaj"] = $"Günlük sesli işlem limiti {Bicim.Para(model.GunlukSesliLimit)} olarak kaydedildi.";
        return RedirectToAction(nameof(Ayarlar));
    }

    // Kilit işlemleri sadece müşterilere uygulanır; yönetici kendini ya da başka yöneticiyi kilitleyemez.
    // Kontrol sunucuda: biri elle POST atsa bile geçemez.
    private async Task<Kullanici?> DegistirilebilirMusteriAsync(string id)
    {
        if (id == _kullaniciYoneticisi.GetUserId(User))
            return null;

        var kullanici = await _kullaniciYoneticisi.FindByIdAsync(id);
        if (kullanici is null || !await _kullaniciYoneticisi.IsInRoleAsync(kullanici, MusteriRolu))
            return null;

        return kullanici;
    }

    // Sadece uygulama içi adrese geri dön (açık yönlendirme olmasın)
    private IActionResult Geri(string? donusAdresi) =>
        Url.IsLocalUrl(donusAdresi) ? LocalRedirect(donusAdresi!) : RedirectToAction(nameof(Kullanicilar));
}
