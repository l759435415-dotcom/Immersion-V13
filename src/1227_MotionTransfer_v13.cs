using System;
using System.IO;
using System.Text.RegularExpressions;

namespace Immersion {
    // Download events are hints. Only the complete, origin-checked MP4 can move.
    internal static class MotionTransfer {
        static readonly Regex PendingName=new Regex(
            @"^[\w-]+\.\d{3,5}x\d{3,5}( \(\d+\))?\.mp4\.(crdownload|part)$",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);

        internal static string Waiting(string folder,FileInfo[] saved,out bool needsSave){
            needsSave=false;
            if(String.IsNullOrEmpty(folder))return null;
            try{
                var cutoff=DateTime.UtcNow.AddHours(-1);
                FileInfo newest=null;
                foreach(var f in new DirectoryInfo(folder).EnumerateFiles("*.mp4.*")){
                    if(f.LastWriteTimeUtc<cutoff || !PendingName.IsMatch(f.Name) ||
                       (f.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)continue;
                    string finalName=Path.GetFileNameWithoutExtension(f.Name);
                    // A lingering browser file must not mask an already saved card.
                    if(Array.Exists(saved,s=>String.Equals(s.Name,finalName,StringComparison.OrdinalIgnoreCase) &&
                        s.Length==f.Length && s.LastWriteTimeUtc>=f.LastWriteTimeUtc))continue;
                    if(newest==null || newest.LastWriteTimeUtc<f.LastWriteTimeUtc)newest=f;
                }
                if(newest==null)return null;
                // This is a hint only. Never play or move a partial file. The browser
                // may still be waiting for Save, scanning it or rejecting the download.
                try{needsSave=MotionDownloads.Complete(newest);}
                catch(IOException){}catch(UnauthorizedAccessException){}
                return Path.GetFileNameWithoutExtension(newest.Name);
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
            return null;
        }

        internal static FileInfo MoveVerified(FileInfo source,string folder,string expected,Func<Stream,string> digest){
            string src=source.FullName;
            long length=source.Length,stamp=source.LastWriteTimeUtc.Ticks;
            string name=Path.GetFileNameWithoutExtension(source.Name);
            if(name.Length>100)name=name.Substring(0,100);
            string target=Path.Combine(folder,name+".mp4");
            for(int n=2;File.Exists(target)||Directory.Exists(target);n++)
                target=Path.Combine(folder,name+" ("+n+").mp4");
            if(!String.Equals(Path.GetPathRoot(src),Path.GetPathRoot(target),StringComparison.OrdinalIgnoreCase)){
                var drive=new DriveInfo(Path.GetPathRoot(folder));
                if(drive.AvailableFreeSpace<length+1024*1024)throw new IOException("Insufficient disk space");
            }
            source.Refresh();
            if(!source.Exists || source.Length!=length || source.LastWriteTimeUtc.Ticks!=stamp ||
               (source.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline|FileAttributes.Temporary))!=0 ||
               !MotionDownloads.FromSite(src) || !MotionDownloads.Complete(source))
                throw new IOException("File is still changing");
            // File.Move never overwrites an existing destination. Preserve the source
            // handle through the rename so a writer cannot change the checked bytes.
            using(var guard=source.Open(FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
                if(guard.Length!=length)throw new IOException("Download changed");
                File.Move(src,target);
                try{
                    var saved=new FileInfo(target);
                    using(var input=saved.Open(FileMode.Open,FileAccess.Read,FileShare.Read)){
                        if(input.Length!=length || digest(input)!=expected)throw new IOException("Move verification failed");
                    }
                    return saved;
                }catch{
                    if(!File.Exists(src) && File.Exists(target))File.Move(target,src);
                    throw;
                }
            }
        }
    }
}