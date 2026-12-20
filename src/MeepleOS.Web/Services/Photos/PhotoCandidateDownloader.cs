using System.Net;
using System.Net.Sockets;

namespace MeepleOS.Web.Services;

internal static class PhotoCandidateDownloader
{
    private static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        ConnectCallback = async (context, ct) =>
        {
            var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct);
            var address = addresses.FirstOrDefault(IsPublic)
                ?? throw new HttpRequestException("De afbeeldingsserver is niet openbaar bereikbaar.");
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                await socket.ConnectAsync(address, context.DnsEndPoint.Port, ct);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
    })
    { Timeout = TimeSpan.FromSeconds(20) };

    internal static async Task<byte[]> DownloadAsync(string imageUrl, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps || uri.Port != 443 || !string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new ArgumentException("Ongeldige afbeeldingslink.");
        }

        using var response = await Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > BoardgamePhotoService.MaxStoredBytes)
        {
            throw new ArgumentException("Deze afbeelding is groter dan 2 MB. Kies een andere.");
        }

        await using var source = await response.Content.ReadAsStreamAsync(ct);
        using var target = new MemoryStream();
        var buffer = new byte[32 * 1024];
        while (true)
        {
            var read = await source.ReadAsync(buffer, ct);
            if (read == 0)
            {
                break;
            }

            if (target.Length + read > BoardgamePhotoService.MaxStoredBytes)
            {
                throw new ArgumentException("Deze afbeelding is groter dan 2 MB. Kies een andere.");
            }

            await target.WriteAsync(buffer.AsMemory(0, read), ct);
        }
        var bytes = target.ToArray();
        if (BoardgamePhotoService.DetectContentType(bytes) is null)
        {
            throw new ArgumentException("De link bevat geen PNG-, JPEG- of WebP-afbeelding.");
        }

        return bytes;
    }

    private static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any)
            || address.IsIPv6LinkLocal || address.IsIPv6Multicast || address.IsIPv6SiteLocal)
        {
            return false;
        }

        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return bytes[0] != 0 && bytes[0] != 10 && bytes[0] != 127 && bytes[0] < 224
                && !(bytes[0] == 169 && bytes[1] == 254)
                && !(bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
                && !(bytes[0] == 192 && bytes[1] == 168)
                && !(bytes[0] == 100 && bytes[1] is >= 64 and <= 127);
        }

        return address.AddressFamily == AddressFamily.InterNetworkV6 && !address.IsIPv6Teredo
            && (bytes[0] & 0xfe) != 0xfc;
    }
}
