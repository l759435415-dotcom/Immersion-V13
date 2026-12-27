using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Immersion {
    // Only missing local ratings need a public lookup. Never send paths, titles or account data.
    internal static class WorkshopRatings {
        const string Endpoint="https://api.steampowered.com/ISteamRemoteStorage/GetPublishedFileDetails/v1/";
        static readonly HttpClient client=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false}){
            Timeout=TimeSpan.FromSeconds(5),MaxResponseContentBufferSize=4194304
        };
        sealed class Envelope {public Response response{get;set;}}
        sealed class Response {public Detail[] publishedfiledetails{get;set;}}
        sealed class Detail {
            public string publishedfileid{get;set;}
            public int result{get;set;}
            public int consumer_app_id{get;set;}
            public Tag[] tags{get;set;}
        }
        sealed class Tag {public string tag{get;set;}}
        sealed class Entry {
            internal WorkshopRating Rating;
            internal DateTime Until;
        }
        static readonly Dictionary<string,Entry> cache=new Dictionary<string,Entry>();
        internal static WorkshopRating Cached(string id){
            lock(cache){
                Entry entry;
                if(cache.TryGetValue(id,out entry) && entry.Until>DateTime.UtcNow)return entry.Rating;
                return WorkshopRating.Unrated;
            }
        }
        internal static Dictionary<string,WorkshopRating> Parse(string json){
            var found=new Dictionary<string,WorkshopRating>();
            var data=new JavaScriptSerializer{MaxJsonLength=4194304,RecursionLimit=32}.Deserialize<Envelope>(json);
            if(data==null || data.response==null || data.response.publishedfiledetails==null)return found;
            foreach(var d in data.response.publishedfiledetails){
                if(d==null || d.result!=1 || d.consumer_app_id!=431960 || d.tags==null || d.publishedfileid==null)continue;
                var r=WorkshopRating.Unrated;
                foreach(var tag in d.tags)if(tag!=null){
                    var next=SteamWallpaper.ReadRating(tag.tag);
                    if(next>r)r=next;
                }
                if(r!=WorkshopRating.Unrated)found[d.publishedfileid]=r;
            }
            return found;
        }
        internal static async Task Resolve(string[] ids,CancellationToken token){
            for(int start=0;start<ids.Length;start+=25){
                token.ThrowIfCancellationRequested();
                var batch=ids.Skip(start).Take(25).ToArray();
                var fields=new Dictionary<string,string>{{"itemcount",batch.Length.ToString()}};
                for(int i=0;i<batch.Length;i++)fields.Add("publishedfileids["+i+"]",batch[i]);
                var found=new Dictionary<string,WorkshopRating>();
                try{
                    using(var form=new FormUrlEncodedContent(fields))
                    using(var response=await client.PostAsync(Endpoint,form,token).ConfigureAwait(false)){
                        if(response.IsSuccessStatusCode)found=Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                    }
                }catch(Exception){token.ThrowIfCancellationRequested();}
                lock(cache)foreach(string id in batch){
                    WorkshopRating r;
                    bool known=found.TryGetValue(id,out r);
                    cache[id]=new Entry{Rating=known?r:WorkshopRating.Everyone,
                        Until=DateTime.UtcNow.AddMinutes(known?360:5)};
                }
            }
        }
    }

    internal partial class Main {
        CancellationTokenSource ratingLookup;
        async void FetchRatings(List<WorkshopItem> items){
            if(ratingLookup!=null)return;
            var ids=items.Where(i=>i.Rating==WorkshopRating.Unrated).Select(i=>i.Id).ToArray();
            if(ids.Length==0)return;
            var lookup=new CancellationTokenSource();
            ratingLookup=lookup;
            try{
                await WorkshopRatings.Resolve(ids,lookup.Token);
                if(!lookup.IsCancellationRequested)QueueWorkshopRefresh();
            }catch(OperationCanceledException){}
            finally{if(ratingLookup==lookup)ratingLookup=null;lookup.Dispose();}
        }
    }
}
