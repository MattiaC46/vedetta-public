using QRCoder;

namespace Vedetta.Server.Identity;

/// <summary>Codice QR come immagine PNG in data URI (ammessa dalla CSP: img-src 'self' data:).</summary>
public static class QrCodeImage
{
    public static string ToPngDataUri(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.Q);
        using var png = new PngByteQRCode(data);
        var bytes = png.GetGraphic(5);
        return "data:image/png;base64," + Convert.ToBase64String(bytes);
    }
}
