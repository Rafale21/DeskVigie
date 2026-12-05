using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Threading;

internal static class ImageDownload
{
    internal static bool TryUrl(string value,out Uri uri)
    {
        if(Uri.TryCreate(value,UriKind.Absolute,out uri)&&
            (uri.Scheme==Uri.UriSchemeHttp||uri.Scheme==Uri.UriSchemeHttps)&&
            !string.IsNullOrEmpty(uri.Host)&&string.IsNullOrEmpty(uri.UserInfo))return true;
        uri=null;
        return false;
    }

    public static Bitmap Read(Uri uri,CancellationToken cancel)
    {
        const int maxBytes=16*1024*1024;
        for(int hops=0;hops<6;hops++)
        {
            cancel.ThrowIfCancellationRequested();
            var request=(HttpWebRequest)WebRequest.Create(uri);
            request.AllowAutoRedirect=false;
            request.Timeout=15000;
            request.ReadWriteTimeout=12000;
            request.Accept="image/*";
            request.CachePolicy=new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
            using(cancel.Register(request.Abort))
            using(var response=(HttpWebResponse)request.GetResponse())
            {
                int status=(int)response.StatusCode;
                if(status==301||status==302||status==303||status==307||status==308)
                {
                    Uri location;
                    if(!Uri.TryCreate(uri,response.Headers[HttpResponseHeader.Location],out location)||
                        !TryUrl(location.AbsoluteUri,out location))
                        throw new IOException("Invalid redirect");
                    uri=location;
                    continue;
                }
                if(status!=200||response.ContentLength>maxBytes)throw new IOException("Unsupported response");
                using(var data=new MemoryStream())
                using(var stream=response.GetResponseStream())
                {
                    var buffer=new byte[32768];
                    int count;
                    while((count=stream.Read(buffer,0,buffer.Length))>0)
                    {
                        cancel.ThrowIfCancellationRequested();
                        if(data.Length+count>maxBytes)throw new IOException("Image too large");
                        data.Write(buffer,0,count);
                    }
                    data.Position=0;
                    using(var image=Image.FromStream(data,false,false))
                    {
                        if(image.Width<=0||image.Height<=0||(long)image.Width*image.Height>24000000)
                            throw new IOException("Image dimensions exceed limit");
                        return new Bitmap(image);
                    }
                }
            }
        }
        throw new IOException("Too many redirects");
    }
}
