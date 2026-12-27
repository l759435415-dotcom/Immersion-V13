using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;

namespace Immersion {
    // One scan at a time, on the download worker. Only verified files get an MP4 name.
    internal sealed class MotionArchive {
        internal sealed class Result {
            internal readonly Dictionary<string,string> Saved=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            internal readonly HashSet<string> Pending=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            internal FileInfo[] Files;
            internal bool Unavailable;
            internal string Waiting;
            internal bool NeedsSave;
        }
        sealed class Stamp {
            internal long Length,Write,Created;
            internal string Hash;
            internal Stamp(FileInfo file){
                Length=file.Length;Write=file.LastWriteTimeUtc.Ticks;Created=file.CreationTimeUtc.Ticks;
            }
        }
        readonly Dictionary<string,Stamp> cache=new Dictionary<string,Stamp>(StringComparer.OrdinalIgnoreCase);
        static string Digest(Stream stream){
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
        }
        string Fingerprint(FileInfo file){
            var stamp=new Stamp(file);
            Stamp prev;
            if(cache.TryGetValue(file.FullName,out prev) && prev.Length==stamp.Length &&
               prev.Write==stamp.Write && prev.Created==stamp.Created)return prev.Hash;
            using(var stream=file.Open(FileMode.Open,FileAccess.Read,FileShare.Read))stamp.Hash=Digest(stream);
            cache[file.FullName]=stamp;
            return stamp.Hash;
        }

        internal Result Sync(string library,string downloads,string edge){
            var result=new Result();
            var seen=new Dictionary<string,FileInfo>();
            var display=new List<FileInfo>();
            var sources=MotionDownloads.Scan(downloads,edge);

            string folder=Path.Combine(library,"MotionBGs");
            bool writable=false;
            try{
                if(Directory.Exists(folder) || (sources!=null && sources.Length!=0)){
                    Directory.CreateDirectory(folder);
                    if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)throw new IOException();
                    foreach(var f in new DirectoryInfo(folder).EnumerateFiles("*.mp4")){
                        try{
                            if(!f.Extension.Equals(".mp4",StringComparison.OrdinalIgnoreCase) ||
                                (f.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0 ||
                                !MotionDownloads.Complete(f))continue;
                            var hash=Fingerprint(f);
                            if(!seen.ContainsKey(hash)){seen.Add(hash,f);display.Add(f);}
                        }catch(IOException){}catch(UnauthorizedAccessException){}
                    }
                    writable=true;
                }
            }catch(IOException){result.Unavailable=true;}catch(UnauthorizedAccessException){result.Unavailable=true;}
            foreach(var f in sources??new FileInfo[0]){
                try{
                    if(writable && !String.Equals(f.DirectoryName,folder,StringComparison.OrdinalIgnoreCase)){
                        var hash=Fingerprint(f);
                        FileInfo saved;
                        if(!seen.TryGetValue(hash,out saved)){
                            saved=MotionTransfer.MoveVerified(f,folder,hash,Digest);
                            cache.Remove(f.FullName);
                            cache[saved.FullName]=new Stamp(saved){Hash=hash};
                            seen.Add(hash,saved);display.Add(saved);
                        }
                        else if(!String.Equals(f.FullName,saved.FullName,StringComparison.OrdinalIgnoreCase)){
                            // Keep duplicate downloads recoverable without adding a second gallery card.
                            var duplicates=Path.Combine(folder,"Duplicates");
                            Directory.CreateDirectory(duplicates);
                            if((File.GetAttributes(duplicates)&FileAttributes.ReparsePoint)!=0)throw new IOException();
                            MotionTransfer.MoveVerified(f,duplicates,hash,Digest);
                            cache.Remove(f.FullName);
                        }
                        result.Saved[f.FullName]=saved.FullName;
                        continue;
                    }
                }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
                if(File.Exists(f.FullName))result.Pending.Add(f.FullName);
            }
            if(sources==null)result.Unavailable=true;
            result.Files=display.OrderByDescending(f=>f.LastWriteTimeUtc).ThenBy(f=>f.Name,StringComparer.OrdinalIgnoreCase).ToArray();
            result.Waiting=MotionTransfer.Waiting(downloads,result.Files,out result.NeedsSave);
            return result;
        }
    }

    internal partial class Main {
        readonly MotionArchive motionArchive=new MotionArchive();
        readonly HashSet<string> motionUnsaved=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool motionSavePending;
        readonly Dictionary<string,string> motionPaths=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        void RememberMotionPaths(Dictionary<string,string> saved){
            foreach(var pair in saved)motionPaths[pair.Key]=pair.Value;
        }
        void MigrateMotionPaths(Dictionary<string,string> paths){
            bool dirty=motionSavePending;
            foreach(var item in lib.Items.Where(s=>s.Video).ToArray()){
                string target;
                if(!paths.TryGetValue(item.FileName,out target) || String.Equals(item.FileName,target,StringComparison.OrdinalIgnoreCase))continue;
                var existing=lib.Items.FirstOrDefault(s=>String.Equals(s.FileName,target,StringComparison.OrdinalIgnoreCase));
                if(existing!=null){
                    existing.Starred|=item.Starred;
                    if(applied==item)applied=existing;
                    lib.Items.Remove(item);
                }else{
                    item.FileName=target;
                    item.Title=Path.GetFileNameWithoutExtension(target);
                }
                dirty=true;
            }
            string replacement;
            if(lib.Login.Wallpaper!=null && paths.TryGetValue(lib.Login.Wallpaper,out replacement) &&
               lib.Login.Wallpaper!=replacement){lib.Login.Wallpaper=replacement;dirty=true;}
            motionSavePending=dirty && !Save();
            if(!motionSavePending)motionPaths.Clear();
        }
    }
}