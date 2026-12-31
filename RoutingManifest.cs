using System;
using System.IO;
using System.Globalization;
using System.Text;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;

internal partial class Installer {
    sealed partial class Wizard {
        static Uri VerifyRoute(string raw,long now){
            if(String.IsNullOrEmpty(raw)||raw.Length>16384)return null;
            try{
                var d=json.Deserialize<Dictionary<string,object>>(raw);
                if(d.Count!=3||!d.ContainsKey("url")||!d.ContainsKey("expires")||!d.ContainsKey("signature"))return null;
                string url=d["url"] as string,expiry=d["expires"] as string,sig=d["signature"] as string;
                long end;
                if(url==null||expiry==null||sig==null||!Int64.TryParse(expiry,NumberStyles.None,CultureInfo.InvariantCulture,out end)||end<=now||end-now>60L*60*24*90)return null;
                var u=Server(url);
                if(u==null||u.Scheme!="https"||u.AbsoluteUri!=url)return null;
                using(var rsa=new RSACryptoServiceProvider()){
                    rsa.PersistKeyInCsp=false;
                    rsa.ImportParameters(new RSAParameters{Modulus=Convert.FromBase64String(BuildEndpoint.Modulus),Exponent=Convert.FromBase64String(BuildEndpoint.Exponent)});
                    byte[] signed=Encoding.UTF8.GetBytes("IndieSoft-routing-v1\n"+url+"\n"+expiry);
                    return rsa.VerifyData(signed,CryptoConfig.MapNameToOID("SHA256"),Convert.FromBase64String(sig))?u:null;
                }
            }catch{return null;}
        }
        static bool RouteTest(){
            if(String.IsNullOrEmpty(BuildEndpoint.ManifestUrl))return true;
            using(var src=typeof(Installer).Assembly.GetManifestResourceStream("ServerRouteFixture.json")){
                if(src==null)return false;
                string raw;using(var rd=new StreamReader(src))raw=rd.ReadToEnd();
                var d=json.Deserialize<Dictionary<string,object>>(raw);
                long end=Int64.Parse((string)d["expires"],CultureInfo.InvariantCulture);
                var good=VerifyRoute(raw,end-60);
                if(good==null||VerifyRoute(raw,end)!=null)return false;
                d["url"]="https://example.invalid/";
                return VerifyRoute(json.Serialize(d),end-60)==null;
            }
        }
        static async Task<Uri> RoutedServer(){
            if(String.IsNullOrEmpty(BuildEndpoint.ManifestUrl))return null;
            using(var request=new HttpRequestMessage(HttpMethod.Get,BuildEndpoint.ManifestUrl)){
                request.Headers.CacheControl=new System.Net.Http.Headers.CacheControlHeaderValue{NoCache=true};
                using(var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead)){
                    if(!response.IsSuccessStatusCode)return null;
                    using(var stream=await response.Content.ReadAsStreamAsync())using(var bytes=new MemoryStream()){
                        byte[] buffer=new byte[4096];int read;
                        while((read=await stream.ReadAsync(buffer,0,buffer.Length))>0){if(bytes.Length+read>16384)return null;bytes.Write(buffer,0,read);}
                        return VerifyRoute(Encoding.UTF8.GetString(bytes.ToArray()),DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                    }
                }
            }
        }
    }
}
