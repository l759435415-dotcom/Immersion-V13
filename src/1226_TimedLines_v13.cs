using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Globalization;
using System.IO;

namespace Immersion {
    internal sealed class TimedLines {
        static readonly Regex tag=new Regex(@"\[([0-9]{1,4}):([0-5]?[0-9])(?:[.:]([0-9]{1,3}))?\]");
        readonly KeyValuePair<int,string>[] lines;
        readonly int offset;
        TimedLines(IEnumerable<KeyValuePair<int,string>> entries,int delay){
            offset=delay;lines=entries.OrderBy(p=>p.Key).ToArray();
        }
        internal bool Empty {get{return lines.Length==0;}}
        public static TimedLines Parse(string text){
            int delay;
            var shift=Regex.Match(text,@"\[offset:\s*([+-]?[0-9]{1,8})\s*\]",RegexOptions.IgnoreCase);
            int.TryParse(shift.Groups[1].Value,out delay);
            var list=new List<KeyValuePair<int,string>>();
            foreach(string line in text.Split('\n')){
                var tags=tag.Matches(line);
                if(tags.Count==0)continue;
                var last=tags[tags.Count-1];
                string label=line.Substring(last.Index+last.Length).Trim();
                foreach(Match m in tags){
                    int stamp=(int.Parse(m.Groups[1].Value)*60+int.Parse(m.Groups[2].Value))*1000
                         +int.Parse(m.Groups[3].Value.PadRight(3,'0'));
                    list.Add(new KeyValuePair<int,string>(stamp,label));
                }
            }
            return new TimedLines(list,delay);
        }
        internal static TimedLines Read(string file){
            if(!File.Exists(file) || new FileInfo(file).Length>1024*1024)return null;
            var result=Parse(File.ReadAllText(file));
            return result.Empty?null:result;
        }
        public string At(double ms){
            int low=0,high=lines.Length;
            while(low<high){
                int mid=(low+high)/2;
                if(lines[mid].Key<=ms+offset)low=mid+1;else high=mid;
            }
            return low==0?"":lines[low-1].Value;
        }
    }
}