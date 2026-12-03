namespace Sesparator.Web.Models.Api;

// GET /api/kartlar yanıtı. Kullanılabilir limit (limit - borç) mobilde ayrıca hesaplanmasın diye hazır gider.
// JSON: id, maskeliKartNo, limit, borc, kullanilabilirLimit, sonOdemeTarihi
public record KartDto(
    int Id,
    string MaskeliKartNo,
    decimal Limit,
    decimal Borc,
    decimal KullanilabilirLimit,
    DateTime SonOdemeTarihi);
