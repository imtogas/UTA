using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace UTA.Player;

internal sealed record ReleaseOffer(Version Version,long Asset,long Bytes,string Digest,string Notes);

internal static class ReleaseFeed
{
    const string Repository="https://api.github.com/repos/imtogas/UTA";
    static readonly HttpClient Api=new(new HttpClientHandler{AllowAutoRedirect=false})
        {Timeout=TimeSpan.FromSeconds(15),MaxResponseContentBufferSize=1024*1024};

    static HttpRequestMessage Request(string target,bool binary=false)
    {
        var request=new HttpRequestMessage(HttpMethod.Get,target==""?Repository:Repository+"/releases/"+target);
        request.Headers.UserAgent.ParseAdd("UTA/"+AppInfo.Version);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(binary?"application/octet-stream":"application/vnd.github+json"));
        return request;
    }

    internal static ReleaseOffer? Parse(JsonElement release,Version installed)
    {
        if(release.GetProperty("draft").GetBoolean()||release.GetProperty("prerelease").GetBoolean())return null;
        var tag=release.GetProperty("tag_name").GetString();
        if(tag is not ['v',..]||!Version.TryParse(tag[1..],out var next)||next.Build<0||next.Revision>=0||
            tag!="v"+next||next<=installed)return null;
        foreach(var asset in release.GetProperty("assets").EnumerateArray())
        {
            if(asset.GetProperty("name").GetString()!=$"UTA-{next}-Setup.exe")continue;
            var digest=asset.GetProperty("digest").GetString();
            long id=asset.GetProperty("id").GetInt64(),size=asset.GetProperty("size").GetInt64();
            if(id<=0||size is <=0 or >536870912||digest is not {Length:71}||
                !digest.StartsWith("sha256:",StringComparison.Ordinal)||!digest[7..].All(Uri.IsHexDigit))
                throw new InvalidDataException("Invalid release asset.");
            var notes=release.TryGetProperty("body",out var body)&&body.ValueKind==JsonValueKind.String
                ? body.GetString()!.Trim() : "";
            return new(next,id,size,digest[7..],notes.Length>1500?notes[..1500]+"…":notes);
        }
        throw new InvalidDataException("Installer missing.");
    }

    internal static bool IsPublicSource(JsonElement repo) =>
        repo.GetProperty("id").GetInt64()==1503416863 &&
        repo.GetProperty("private").ValueKind==JsonValueKind.False &&
        string.Equals(repo.GetProperty("full_name").GetString(),"imtogas/UTA",StringComparison.OrdinalIgnoreCase);

    internal static async Task<ReleaseOffer?> Latest(CancellationToken stop)
    {
        using var identity=Request("");
        using var metadata=await Api.SendAsync(identity,stop);
        metadata.EnsureSuccessStatusCode();
        using var repo=JsonDocument.Parse(await metadata.Content.ReadAsByteArrayAsync(stop));
        if(!IsPublicSource(repo.RootElement))throw new InvalidDataException();
        using var request=Request("latest");
        using var response=await Api.SendAsync(request,stop);
        response.EnsureSuccessStatusCode();
        using var json=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(stop));
        return Parse(json.RootElement,Version.Parse(AppInfo.Version.Split('-')[0]));
    }

    internal static async Task Download(ReleaseOffer offer,Stream destination,CancellationToken stop,Action<long>? progress=null)
    {
        using var request=Request($"assets/{offer.Asset}",true);
        using var first=await Api.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,stop);
        var location=first.Headers.Location;
        // Follow only the expected GitHub asset hosts.
        if(location!=null && (!location.IsAbsoluteUri||location.Scheme!="https"||!location.IsDefaultPort||
            location.UserInfo!=""||location.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com")))
            throw new InvalidDataException("Unexpected redirect.");
        using var redirect=location==null?null:await Api.GetAsync(location,HttpCompletionOption.ResponseHeadersRead,stop);
        using var source=await (redirect??first).EnsureSuccessStatusCode().Content.ReadAsStreamAsync(stop);
        await CopyVerified(offer,source,destination,stop,progress).ConfigureAwait(false);
    }

    internal static async Task CopyVerified(ReleaseOffer offer,Stream source,Stream destination,CancellationToken stop,Action<long>? progress)
    {
        long lastReport=Environment.TickCount64-120;
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer=new byte[81920];
        long bytes=0;
        int n;
        while((n=await source.ReadAsync(buffer,stop).ConfigureAwait(false))>0)
        {
            if((bytes+=n)>offer.Bytes)throw new InvalidDataException("Unexpected size.");
            hash.AppendData(buffer,0,n);
            await destination.WriteAsync(buffer.AsMemory(0,n),stop).ConfigureAwait(false);
            long now=Environment.TickCount64;
            if(bytes<offer.Bytes && now-lastReport>=100){progress?.Invoke(bytes);lastReport=now;}
        }
        if(bytes!=offer.Bytes||!Convert.ToHexString(hash.GetHashAndReset()).Equals(offer.Digest,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Installer integrity check failed.");
        progress?.Invoke(bytes);
    }
}
