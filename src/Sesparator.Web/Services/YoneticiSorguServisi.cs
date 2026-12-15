using Microsoft.EntityFrameworkCore;
using Sesparator.Web.Data;
using Sesparator.Web.Models;
using Sesparator.Web.Models.Api;
using Sesparator.Web.Models.Yonetici;

namespace Sesparator.Web.Services;

// Yönetici paneli sorguları. Web (YoneticiController) ve mobil (YoneticiApiController) aynı sorguları kullanır.
public class YoneticiSorguServisi
{
    private const string MusteriRolu = "Musteri";
    private const int SayfaBoyutu = 50;
    private const int DetaydakiIslemSayisi = 20;
    private const int ListelenecekKomutSayisi = 100;
    private const int OzetteIslemSayisi = 10;
    private const int OzetteKomutSayisi = 5;

    private readonly UygulamaDbContext _db;

    public YoneticiSorguServisi(UygulamaDbContext db)
    {
        _db = db;
    }

    // Sadece Musteri rolündeki kullanıcılar (yönetici listeye hiç girmez). Tek SQL sorgusuna çevrilir.
    private IQueryable<Kullanici> Musteriler() =>
        _db.Users.Where(k => _db.UserRoles.Any(ur => ur.UserId == k.Id &&
            _db.Roles.Any(r => r.Id == ur.RoleId && r.Name == MusteriRolu)));

    // Kullanıcı + hesap sayısı + TRY bakiye toplamı, tek sorguda
    private static IQueryable<KullaniciSatiri> SatiraCevir(IQueryable<Kullanici> kullanicilar) =>
        kullanicilar.Select(k => new KullaniciSatiri
        {
            Id = k.Id,
            AdSoyad = k.Ad + " " + k.Soyad,
            Eposta = k.Email ?? "",
            HesapSayisi = k.Hesaplar.Count,
            ToplamBakiye = k.Hesaplar.Where(h => h.ParaBirimi == "TRY").Sum(h => h.Bakiye),
            KilitBitisi = k.LockoutEnd
        });

    // Entity yerine sadece tabloda gereken alanlar çekilir
    private static IQueryable<IslemSatiri> SatiraCevir(IQueryable<Islem> islemler) =>
        islemler.Select(i => new IslemSatiri
        {
            Id = i.Id,
            Tarih = i.Tarih,
            MusteriId = i.Hesap!.KullaniciId,
            MusteriAdSoyad = i.Hesap.Kullanici!.Ad + " " + i.Hesap.Kullanici.Soyad,
            HesapIban = i.Hesap.Iban,
            ParaBirimi = i.Hesap.ParaBirimi,
            IslemTuru = i.IslemTuru,
            Kanal = i.Kanal,
            Durum = i.Durum,
            Tutar = i.Tutar,
            Aciklama = i.Aciklama
        });

    // Aynı saniyedeki işlemler de sabit sırada kalsın (sayfalama kaymasın)
    private static IQueryable<Islem> YenidenEskiye(IQueryable<Islem> islemler) =>
        islemler.OrderByDescending(i => i.Tarih).ThenByDescending(i => i.Id);

    // Konuşma kaydından tabloda gereken alanlar (müşteri adı Kullanicilar tablosundan JOIN ile gelir)
    private static IQueryable<KonusmaSatiri> SatiraCevir(IQueryable<AsistanLogu> loglar) =>
        loglar.Select(l => new KonusmaSatiri
        {
            Id = l.Id,
            Tarih = l.Tarih,
            MusteriId = l.KullaniciId,
            MusteriAdSoyad = l.Kullanici!.Ad + " " + l.Kullanici.Soyad,
            SoylenenMetin = l.SoylenenMetin,
            Niyet = l.Niyet,
            IslemBilgisi = l.IslemBilgisi,
            Sonuc = l.Sonuc
        });

    // Anlaşılamayan: Gemini cümleyi anlamadı (BILINMIYOR) ya da hata verdi (Niyet boş)
    private IQueryable<AsistanLogu> Anlasilamayanlar() =>
        _db.AsistanLoglari.Where(l => l.Niyet == null || l.Niyet == Niyetler.Bilinmiyor);

    private static int ToplamSayfa(int toplam) =>
        Math.Max(1, (int)Math.Ceiling(toplam / (double)SayfaBoyutu));

    public async Task<YoneticiOzetModeli> OzetAsync()
    {
        // Aralık karşılaştırması: Tarih sütunu fonksiyona sokulmadığı için indeks kullanılabilir
        var bugun = DateTime.Today;
        var yarin = bugun.AddDays(1);
        var bugunku = _db.Islemler.Where(i => i.Tarih >= bugun && i.Tarih < yarin);

        return new YoneticiOzetModeli
        {
            MusteriSayisi = await Musteriler().CountAsync(),
            BugunkuIslemSayisi = await bugunku.CountAsync(),
            BugunkuSesliIslemSayisi = await bugunku.CountAsync(i => i.Kanal == IslemKanali.Ses),
            BekleyenIslemSayisi = await _db.Islemler.CountAsync(i => i.Durum == IslemDurumu.Beklemede),
            BugunkuAnlasilamayanSayisi = await Anlasilamayanlar().CountAsync(l => l.Tarih >= bugun && l.Tarih < yarin),
            SonIslemler = await SatiraCevir(YenidenEskiye(_db.Islemler).Take(OzetteIslemSayisi))
                .AsNoTracking().ToListAsync(),
            SikAnlasilamayanlar = await AnlasilamayanKomutlarAsync(OzetteKomutSayisi)
        };
    }

    public async Task<List<KullaniciSatiri>> KullanicilarAsync(string? arama)
    {
        var sorgu = Musteriler();
        if (!string.IsNullOrWhiteSpace(arama))
        {
            var a = arama.Trim();
            sorgu = sorgu.Where(k => k.Ad.Contains(a) || k.Soyad.Contains(a) ||
                                     (k.Ad + " " + k.Soyad).Contains(a) || k.Email!.Contains(a));
        }

        return await SatiraCevir(sorgu.OrderBy(k => k.Ad).ThenBy(k => k.Soyad))
            .AsNoTracking().ToListAsync();
    }

    // Müşteri değilse (ör. yönetici Id'si) null döner
    public async Task<KullaniciDetayModeli?> KullaniciDetayAsync(string id)
    {
        var kullanici = await SatiraCevir(Musteriler().Where(k => k.Id == id))
            .AsNoTracking().FirstOrDefaultAsync();
        if (kullanici is null)
            return null;

        var hesaplar = await _db.Hesaplar.AsNoTracking()
            .Where(h => h.KullaniciId == id)
            .OrderBy(h => h.HesapTuru)
            .ToListAsync();

        var sonIslemler = await SatiraCevir(YenidenEskiye(_db.Islemler.Where(i => i.Hesap!.KullaniciId == id))
                .Take(DetaydakiIslemSayisi))
            .AsNoTracking().ToListAsync();

        return new KullaniciDetayModeli
        {
            Kullanici = kullanici,
            Hesaplar = hesaplar,
            SonIslemler = sonIslemler
        };
    }

    // filtre.Sayfa geçerli aralığa çekilir (sayfa linkleri doğru çıksın)
    // Bitiş başlangıçtan önce girildiyse yer değiştirilir (yoksa sonuç hep boş gelirdi).
    // Filtre nesnesi değiştiği için formda da düzeltilmiş tarihler görünür.
    private static (DateTime?, DateTime?) Sirala(DateTime? bas, DateTime? bit) =>
        bas > bit ? (bit, bas) : (bas, bit);

    public async Task<IslemIzlemeModeli> IslemlerAsync(IslemFiltresi filtre)
    {
        (filtre.BaslangicTarihi, filtre.BitisTarihi) = Sirala(filtre.BaslangicTarihi, filtre.BitisTarihi);

        // Sadece doldurulan filtreler eklenir
        var sorgu = _db.Islemler.AsQueryable();
        if (filtre.BaslangicTarihi is { } bas)
            sorgu = sorgu.Where(i => i.Tarih >= bas.Date);
        if (filtre.BitisTarihi is { } bit)
        {
            var sonraki = bit.Date.AddDays(1);   // bitiş günü de dahil
            sorgu = sorgu.Where(i => i.Tarih < sonraki);
        }
        if (filtre.Kanal is { } kanal)
            sorgu = sorgu.Where(i => i.Kanal == kanal);
        if (filtre.Durum is { } durum)
            sorgu = sorgu.Where(i => i.Durum == durum);
        if (filtre.Tur is { } tur)
            sorgu = sorgu.Where(i => i.IslemTuru == tur);

        var toplam = await sorgu.CountAsync();
        var toplamSayfa = ToplamSayfa(toplam);
        filtre.Sayfa = Math.Clamp(filtre.Sayfa, 1, toplamSayfa);

        var islemler = await SatiraCevir(YenidenEskiye(sorgu)
                .Skip((filtre.Sayfa - 1) * SayfaBoyutu)
                .Take(SayfaBoyutu))
            .AsNoTracking().ToListAsync();

        return new IslemIzlemeModeli
        {
            Filtre = filtre,
            Islemler = islemler,
            ToplamKayit = toplam,
            ToplamSayfa = toplamSayfa
        };
    }

    public async Task<KonusmaKaydiModeli> KonusmalarAsync(KonusmaFiltresi filtre)
    {
        (filtre.BaslangicTarihi, filtre.BitisTarihi) = Sirala(filtre.BaslangicTarihi, filtre.BitisTarihi);

        var sorgu = filtre.SadeceAnlasilamayan ? Anlasilamayanlar() : _db.AsistanLoglari.AsQueryable();

        if (filtre.BaslangicTarihi is { } bas)
            sorgu = sorgu.Where(l => l.Tarih >= bas.Date);
        if (filtre.BitisTarihi is { } bit)
        {
            var sonraki = bit.Date.AddDays(1);   // bitiş günü de dahil
            sorgu = sorgu.Where(l => l.Tarih < sonraki);
        }
        if (!string.IsNullOrWhiteSpace(filtre.Niyet))
            sorgu = sorgu.Where(l => l.Niyet == filtre.Niyet);
        if (!string.IsNullOrWhiteSpace(filtre.Arama))
        {
            var a = filtre.Arama.Trim();
            sorgu = sorgu.Where(l => l.SoylenenMetin.Contains(a) ||
                                     (l.Kullanici!.Ad + " " + l.Kullanici.Soyad).Contains(a));
        }

        var toplam = await sorgu.CountAsync();
        var toplamSayfa = ToplamSayfa(toplam);
        filtre.Sayfa = Math.Clamp(filtre.Sayfa, 1, toplamSayfa);

        var konusmalar = await SatiraCevir(sorgu
                .OrderByDescending(l => l.Tarih).ThenByDescending(l => l.Id)
                .Skip((filtre.Sayfa - 1) * SayfaBoyutu)
                .Take(SayfaBoyutu))
            .AsNoTracking().ToListAsync();

        return new KonusmaKaydiModeli
        {
            Filtre = filtre,
            Konusmalar = konusmalar,
            ToplamKayit = toplam,
            ToplamSayfa = toplamSayfa
        };
    }

    // Aynı cümleler gruplanır; en sık anlaşılamayan komut en üstte
    public Task<List<AnlasilamayanKomutSatiri>> AnlasilamayanKomutlarAsync(int adet = ListelenecekKomutSayisi) =>
        Anlasilamayanlar()
            .GroupBy(l => l.SoylenenMetin)
            .Select(g => new AnlasilamayanKomutSatiri
            {
                Metin = g.Key,
                Sayi = g.Count(),
                HataSayisi = g.Count(l => l.Niyet == null),
                SonTarih = g.Max(l => l.Tarih)
            })
            .OrderByDescending(k => k.Sayi)
            .ThenByDescending(k => k.SonTarih)
            .Take(adet)
            .ToListAsync();

    public async Task<int> GunlukSesliLimitAsync()
    {
        var ayar = await _db.SistemAyarlari.AsNoTracking().FirstAsync();
        return (int)ayar.GunlukSesliLimit;
    }

    public async Task GunlukSesliLimitKaydetAsync(int limit)
    {
        var ayar = await _db.SistemAyarlari.FirstAsync();
        ayar.GunlukSesliLimit = limit;
        await _db.SaveChangesAsync();
    }
}
