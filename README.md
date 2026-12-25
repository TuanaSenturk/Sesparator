# Sesparator – Sesli Bankacılık Asistanı

Bankacılık işlemlerinin konuşarak yapılabildiği web uygulaması. Gemini yalnızca kullanıcının isteğini anlar; yetki, bakiye ve limit kontrolleri sunucuda yapılır.

BLM4581 dönem projesi – Tuana Şentürk, Ahmet Cevat Deniz

## Teknolojiler
ASP.NET Core MVC (.NET 10), Entity Framework Core, MS SQL Server, ASP.NET Core Identity, JWT, Swagger, Google Gemini API

## Gereksinimler
- .NET SDK 10.0.402 veya üstü (10.0.x)
- SQL Server
- EF Core aracı: `dotnet tool install --global dotnet-ef`
- Gemini API anahtarı: https://aistudio.google.com

## Kurulum

### 1. Projeyi indirin
```
git clone https://github.com/TuanaSenturk/Sesparator.git
cd Sesparator/src/Sesparator.Web
```

### 2. Gizli anahtarları ekleyin
Anahtarlar depoda tutulmaz. Bu adım veritabanı adımından önce yapılmalıdır.
```
dotnet user-secrets set "Jwt:Anahtar" "EN_AZ_32_KARAKTERLIK_RASTGELE_METIN"
dotnet user-secrets set "Gemini:ApiAnahtari" "GEMINI_ANAHTARINIZ"
```
Kontrol: `dotnet user-secrets list`

### 3. Veritabanı bağlantısı
Varsayılan sunucu `localhost`, veritabanı `SesparatorDb`, giriş Windows kimlik doğrulamasıdır. SQL Server Express kullanıyorsanız:
```
dotnet user-secrets set "ConnectionStrings:VarsayilanBaglanti" "Server=localhost\SQLEXPRESS;Database=SesparatorDb;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true"
```

### 4. Migration'ları uygulayın
```
dotnet ef database update
```
Veritabanını, tabloları ve örnek verileri oluşturur. Visual Studio'da karşılığı: Package Manager Console → `Update-Database`

### 5. Çalıştırın
```
dotnet run --launch-profile http
```
- Uygulama: http://localhost:5231
- Swagger: http://localhost:5231/swagger

## Test hesapları
Tüm şifreler: `Test123!`

| Rol | E-posta |
|---|---|
| Müşteri | ada.koc@sesparator.test |
| Müşteri | ayse.yilmaz@sesparator.test |
| Yönetici | yonetici@sesparator.test |

## Örnek komutlar
- "Bakiyem ne kadar?"
- "Anneme 500 lira gönder" → "Evet" / "Vazgeç"
- "Kart borcum ne kadar?", "Kart borcumun 500 lirasını öde"
- "Bu ay ne kadar harcadım?"
- "Ali Demir'i ekle, IBAN TR..., takma adı Komşum olsun"

## Kendi API'miz: Kayıtlı Alıcılar
`/api/kayitli-alicilar` (JWT ve Müşteri rolü gerekir)

| İstek | Adres |
|---|---|
| GET | `/api/kayitli-alicilar` |
| GET | `/api/kayitli-alicilar/{id}` |
| POST | `/api/kayitli-alicilar` |
| PUT | `/api/kayitli-alicilar/{id}` |
| DELETE | `/api/kayitli-alicilar/{id}` |

Swagger'da `POST /api/oturum/giris` ile token alın, **Authorize** düğmesine yapıştırın.

## Sık karşılaşılan hatalar
- **"Jwt:Anahtar ayarlanmamış":** 2. adımı yapın.
- **Asistan çalışmıyor:** `Gemini:ApiAnahtari` eksik ya da hatalıdır.
- **"Kotası tükendi":** Ücretsiz Gemini kotası dolmuştur.
- **"Invalid object name":** 4. adımı yapın.