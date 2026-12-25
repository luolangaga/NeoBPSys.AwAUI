using System.Net;
using System.Net.Http;
using System.Security.Cryptography;

namespace neo_bpsys_wpf.Core.Helpers;

/// <summary>Portable, explicit remote-image opt-in with original bounded download rules.</summary>
internal sealed class RemoteImageLoader
{
    private const long MaxImageBytes = 20L * 1024 * 1024;
    private const int MaxRedirects = 3;
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    { Timeout = TimeSpan.FromSeconds(30) };
    private CancellationTokenSource? _request;
    private Uri? _currentUri;
    private bool _started;
    private readonly object _requestGate = new();
    internal bool HasStarted => _started;

    internal bool TryLoad(string source, Action<AssetImage> apply)
    {
        if (!ImageHelper.AllowRemoteImages || !Uri.TryCreate(source, UriKind.Absolute, out var uri)
            || !RemoteUriSafety.IsSafeRemoteHttpUri(uri)) return false;
        if (_started && _currentUri == uri) return true;
        Reset();
        _started = true;
        _currentUri = uri;
        var request = new CancellationTokenSource();
        lock(_requestGate) _request = request;
        var context = SynchronizationContext.Current;
        _ = LoadAsync(uri, request, context, apply);
        return true;
    }

    internal void Reset()
    {
        lock(_requestGate)
        {
            _request?.Cancel();
            _request = null;
            _currentUri = null;
            _started = false;
        }
    }

    private async Task LoadAsync(Uri uri, CancellationTokenSource request, SynchronizationContext? context, Action<AssetImage> apply)
    {
        var scheduled = false;
        try
        {
            var token = request.Token;
            var bytes = await DownloadImageBytesAsync(uri, token).ConfigureAwait(false);
            var extension = DetectImage(bytes) ?? throw new InvalidDataException("Unsupported image data.");
            var folder = Path.Combine(AppConstants.AppDataPath,"Cache","RemoteImages");
            Directory.CreateDirectory(folder);
            var target = Path.Combine(folder,Convert.ToHexString(SHA256.HashData(bytes)) + extension);
            if (!File.Exists(target))
            {
                var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    await File.WriteAllBytesAsync(temp,bytes,token).ConfigureAwait(false);
                    try { File.Move(temp,target,false); }
                    catch(IOException) when(File.Exists(target)) { }
                }
                finally { if(File.Exists(temp)) File.Delete(temp); }
            }
            token.ThrowIfCancellationRequested();
            void Complete()
            {
                lock(_requestGate)
                {
                    try
                    {
                        if (ReferenceEquals(_request,request) && !request.IsCancellationRequested)
                            apply(new AssetImage(target));
                    }
                    finally
                    {
                        if(ReferenceEquals(_request,request)) _request = null;
                        request.Dispose();
                    }
                }
            }
            scheduled = true;
            try
            {
                if (ImageHelper.DispatchToUi is { } dispatch) dispatch(Complete);
                else if(context is not null) context.Post(_=>Complete(),null);
                else Complete();
            }
            catch { scheduled = false; throw; }
        }
        catch (OperationCanceledException) { }
        catch (Exception) { }
        finally
        {
            if(!scheduled)
            {
                lock(_requestGate)
                {
                    if(ReferenceEquals(_request,request)) _request = null;
                    request.Dispose();
                }
            }
        }
    }

    internal static string? DetectImage(ReadOnlySpan<byte> data)
    {
        if(data.StartsWith(new byte[]{137,80,78,71,13,10,26,10})) return ".png";
        if(data.StartsWith(new byte[]{255,216,255})) return ".jpg";
        if(data.StartsWith("GIF87a"u8)||data.StartsWith("GIF89a"u8)) return ".gif";
        if(data.Length>=12 && data[..4].SequenceEqual("RIFF"u8) && data.Slice(8,4).SequenceEqual("WEBP"u8)) return ".webp";
        if(data.StartsWith("BM"u8)) return ".bmp";
        return null;
    }
    private static async Task<byte[]> DownloadImageBytesAsync(Uri initialUri, CancellationToken cancellationToken)
    {
        var currentUri = initialUri;
        for (var redirect = 0; redirect <= MaxRedirects; redirect++)
        {
            if (!await RemoteUriSafety.IsPublicHostAsync(currentUri, cancellationToken).ConfigureAwait(false))
            {
                throw new InvalidOperationException("Remote image host is not a public address.");
            }

            using var response = await Client
                .GetAsync(currentUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);

            if (response.StatusCode is HttpStatusCode.MovedPermanently
                or HttpStatusCode.Redirect
                or HttpStatusCode.RedirectMethod
                or HttpStatusCode.TemporaryRedirect
                or HttpStatusCode.PermanentRedirect)
            {
                var location = response.Headers.Location;
                if (location is null)
                {
                    throw new InvalidOperationException("Remote image redirect has no location.");
                }

                currentUri = location.IsAbsoluteUri ? location : new Uri(currentUri, location);
                continue;
            }

            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentType?.MediaType is not ("image/png" or "image/jpeg" or "image/webp" or "image/gif" or "image/bmp" or "application/octet-stream"))
                throw new InvalidDataException("Unsupported image content type.");

            var contentLength = response.Content.Headers.ContentLength;
            if (contentLength is > MaxImageBytes)
            {
                throw new InvalidDataException("Remote image exceeds the size limit.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var buffer = new MemoryStream(contentLength is > 0 and <= MaxImageBytes
                ? (int)contentLength.Value
                : 64 * 1024);
            var chunk = new byte[64 * 1024];
            long total = 0;
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > MaxImageBytes)
                {
                    throw new InvalidDataException("Remote image exceeds the size limit.");
                }

                buffer.Write(chunk, 0, read);
            }

            return buffer.ToArray();
        }

        throw new InvalidDataException("Remote image has too many redirects.");
    }
}
