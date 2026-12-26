using System;
using System.Collections.Generic;
using System.IO;

namespace Immersion {
    internal sealed class LaunchIndex {
        const int PageSize=21;
        readonly List<string> hits=new List<string>();
        public int Page {get;private set;}
        public int Pages {get{return Math.Max(1,(hits.Count+PageSize-1)/PageSize);}}
        public List<string> Visible {
            get{
                int start=Page*PageSize;
                return hits.GetRange(start,Math.Min(PageSize,hits.Count-start));
            }
        }
        public void Reset(IEnumerable<string> paths,string query){
            hits.Clear();
            var words=(query??"").Split(new[]{' ','\t','\u3000'},StringSplitOptions.RemoveEmptyEntries);
            foreach(string path in paths){
                var name=Path.GetFileNameWithoutExtension(path);
                if(Array.TrueForAll(words,w=>name.IndexOf(w,StringComparison.OrdinalIgnoreCase)>=0))hits.Add(path);
            }
            Page=0;
        }
        public bool Move(int delta){
            int old=Page;
            Page=Math.Max(0,Math.Min(Page+delta,Pages-1));
            return Page!=old;
        }
    }
}
