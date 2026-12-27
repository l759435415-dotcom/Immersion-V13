using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Immersion {
    internal sealed class ReleaseUpdate {
        const string Repo="/l759435415-dotcom/Immersion-V13/releases/";
        const string Host="https://github.com";
        const string Asset="Immersion-V13-Windows-x64.exe";
        const long Limit=256L*1024*1024;
        static readonly string Self=Assembly.GetExecutingAssembly().Location;
        internal static readonly Version Current=Assembly.GetExecutingAssembly().GetName().Version;
        internal readonly Version Version;
        internal readonly string Hash;
        internal string Tag{get{return "v"+Version.ToString(3);}}
        internal string Url{get{return Host+Repo+"download/"+Tag+"/"+Asset;}}
        internal ReleaseUpdate(Version version,string hash){Version=version;Hash=hash;}
        internal static Version ParseTag(string url){
            string prefix=Host+Repo+"tag/v";
            if(url==null || !url.StartsWith(prefix,StringComparison.Ordinal))throw new InvalidDataException();
            string tag=url.Substring(prefix.Length);
            if(!Regex.IsMatch(tag,@"\A[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z"))throw new InvalidDataException();
            var v=new Version(tag+".0");
            if(v.ToString(3)!=tag)throw new InvalidDataException();
            return v;
        }
        internal static string Digest(string html,Version v){
            string link="href=\""+Repo+"download/v"+v.ToString(3)+"/"+Asset+"\"";
            foreach(string row in html.Split(new[]{"</li>"},StringSplitOptions.None)){
                if(!row.Contains(link))continue;
                var hash=Regex.Match(row,@"sha256:([0-9a-f]{64})\b");
                if(hash.Success)return hash.Groups[1].Value;
            }
            throw new InvalidDataException();
        }
        static HttpClient Client(int seconds){
            var c=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,SslProtocols=System.Security.Authentication.SslProtocols.Tls12}){
                Timeout=TimeSpan.FromSeconds(seconds),MaxResponseContentBufferSize=2000000
            };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Immersion/"+Current.ToString(3));
            return c;
        }
        internal static async Task<ReleaseUpdate> Check(){
            using(var c=Client(12))
            using(var request=new HttpRequestMessage(HttpMethod.Head,Host+Repo+"latest"))
            using(var head=await c.SendAsync(request).ConfigureAwait(false)){
                var uri=head.Headers.Location;
                if((int)head.StatusCode/100!=3 || uri==null)throw new HttpRequestException();
                var v=ParseTag(new Uri(new Uri(Host),uri).AbsoluteUri);
                if(v<=Current)return null;
                string html=await c.GetStringAsync(Host+Repo+"expanded_assets/v"+v.ToString(3)).ConfigureAwait(false);
                return new ReleaseUpdate(v,Digest(html,v));
            }
        }
        internal static string FileDigest(string path){
            using(var stream=File.OpenRead(path))using(var sha=SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
        }
        internal void Verify(string path){
            if(Version<=Current || FileDigest(path)!=Hash)throw new InvalidDataException();
            var meta=AssemblyName.GetAssemblyName(path);
            if(meta.Name!=Assembly.GetExecutingAssembly().GetName().Name || meta.Version!=Version)
                throw new InvalidDataException();
        }
        internal static bool AllowedAsset(Uri uri){
            return uri!=null && uri.IsAbsoluteUri && uri.Scheme=="https" && uri.IsDefaultPort && uri.UserInfo=="" &&
                (uri.Host=="release-assets.githubusercontent.com" || uri.Host=="objects.githubusercontent.com");
        }
        internal async Task<string> Stage(IProgress<int> progress,CancellationToken cancellation){
            string dir=Path.Combine(Path.GetDirectoryName(Self),"ImmersionData","Updates",Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string staged=Path.Combine(dir,"release.bin");
            using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            using(var c=Client(120)){
                timeout.CancelAfter(TimeSpan.FromMinutes(4));
                var token=timeout.Token;
                using(var first=await c.GetAsync(Url,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false)){
                    var location=first.Headers.Location;
                    if((int)first.StatusCode/100!=3 || !AllowedAsset(location))throw new InvalidDataException();
                    using(var response=await c.GetAsync(location,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false)){
                        response.EnsureSuccessStatusCode();
                        long length=response.Content.Headers.ContentLength??0;
                        if(length>Limit)throw new InvalidDataException();
                        using(var input=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        using(var output=new FileStream(staged,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true)){
                            var buf=new byte[81920];int n,last=-1;long bytes=0;
                            while((n=await input.ReadAsync(buf,0,buf.Length,token).ConfigureAwait(false))!=0){
                                bytes+=n;if(bytes>Limit)throw new InvalidDataException();
                                await output.WriteAsync(buf,0,n,token).ConfigureAwait(false);
                                int pct=length>0?(int)(100*bytes/length):0;
                                if(pct!=last){progress.Report(pct);last=pct;}
                            }
                            if(length!=0 && length!=bytes)throw new InvalidDataException();
                        }
                    }
                }
                token.ThrowIfCancellationRequested();
                Verify(staged);
                File.Copy(Self,Path.Combine(dir,Path.GetFileName(Self)));
                return dir;
            }
        }
        internal async Task<bool> PrepareSwap(string dir,bool hidden){
            string backup=Path.Combine(dir,Path.GetFileName(Self));
            using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\Immersion.Update."+Path.GetFileName(dir))){
                var args="--install-release "+Process.GetCurrentProcess().Id+" "+Hash+" "+Tag+" "+(hidden?"tray":"show");
                using(var helper=Process.Start(new ProcessStartInfo(backup,args){UseShellExecute=false,WorkingDirectory=dir})){
                    if(helper==null)return false;
                    return await Task.Run(()=>ready.WaitOne(15000));
                }
            }
        }
        internal static int Install(string[] args){
            try{
                if(args.Length!=5 || !Regex.IsMatch(args[2],@"\A[a-f0-9]{64}\z"))return 2;
                var dir=new FileInfo(Self).Directory;
                if(!Regex.IsMatch(dir.Name,@"\A[a-f0-9]{32}\z") || dir.Parent.Name!="Updates" ||
                    dir.Parent.Parent.Name!="ImmersionData")return 3;
                string target=Path.Combine(dir.Parent.Parent.Parent.FullName,Path.GetFileName(Self));
                var release=new ReleaseUpdate(ParseTag(Host+Repo+"tag/"+args[3]),args[2]);
                string staged=Path.Combine(dir.FullName,"release.bin");
                using(var parent=Process.GetProcessById(Int32.Parse(args[1]))){
                    if(!String.Equals(parent.MainModule.FileName,target,StringComparison.OrdinalIgnoreCase) ||
                        FileDigest(Self)!=FileDigest(target))return 4;
                    release.Verify(staged);
                    using(var ready=EventWaitHandle.OpenExisting(@"Local\Immersion.Update."+dir.Name))ready.Set();
                    if(!parent.WaitForExit(30000))return 5;
                }
                return release.ReplaceAndStart(staged,target,Self,args[4]=="tray"?"--login":"--home");
            }catch(Exception){return 1;}
        }
        internal int ReplaceAndStart(string staged,string target,string backup,string args){
            bool replaced=false;
            try{
                Verify(staged);
                if(FileDigest(target)!=FileDigest(backup))throw new InvalidDataException();
                File.Replace(staged,target,null);replaced=true;
                Verify(target);
                using(var child=Process.Start(new ProcessStartInfo(target,args){
                    WorkingDirectory=Path.GetDirectoryName(target),UseShellExecute=false
                })){
                    if(child!=null && !child.WaitForExit(3500))return 0;
                    if(child!=null && child.ExitCode==0)return 0;
                }
            }catch(Exception){}
            if(replaced){
                string restore=Path.Combine(Path.GetDirectoryName(backup),"restore.bin");
                File.Copy(backup,restore);
                File.Replace(restore,target,staged);
            }
            using(var old=Process.Start(new ProcessStartInfo(target,args){
                WorkingDirectory=Path.GetDirectoryName(target),UseShellExecute=false
            })){}
            return 6;
        }
    }
}
