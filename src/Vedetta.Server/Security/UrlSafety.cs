namespace Vedetta.Server.Security;

/// <summary>Protezione dagli open redirect: dopo il login si torna solo a pagine di questo server.</summary>
public static class UrlSafety
{
    public static bool IsLocal(string? url)
    {
        if (string.IsNullOrEmpty(url) || url[0] != '/')
        {
            return false;
        }

        if (url.Length == 1)
        {
            return true;
        }

        // "//host" e "/\host" sono indirizzi esterni per i browser.
        return url[1] != '/' && url[1] != '\\' && !url.Any(char.IsControl);
    }

    public static string LocalOrRoot(string? url) => IsLocal(url) ? url! : "/";
}
