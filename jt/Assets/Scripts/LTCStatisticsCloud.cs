using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using LTCCognitiveAssessment;
using LTC.Identity;
using UnityEngine;
using UnityEngine.Networking;
using Newtonsoft.Json.Linq;

// Read-only, player-authorized endpoint. No admin credentials or arbitrary player IDs.
public static class LTCStatisticsCloud
{
    static readonly CognitiveDomain[] RadarDomains={
        CognitiveDomain.AttentionInhibitoryControl,CognitiveDomain.ProcessingSpeedVisualSearch,
        CognitiveDomain.ExecutiveFunctionNumericalReasoning,CognitiveDomain.WorkingMemory,
        CognitiveDomain.VisuospatialAbility,CognitiveDomain.WorkingMemory,
        CognitiveDomain.Language,CognitiveDomain.ProcessingSpeedVisualSearch
    };

    internal sealed class RadarHistory
    {
        readonly List<(int game,DateTimeOffset date,float score,int level,string input)> rows=new();
        readonly HashSet<string> seen=new();
        public bool ReadPage(int game,string json)
        {
            var page=JObject.Parse(json);
            if(!(page.GetValue("Rows",StringComparison.OrdinalIgnoreCase) is JArray items))
                throw new FormatException();
            foreach(JObject row in items)
            {
                JToken Field(string name)=>row.GetValue(name,StringComparison.OrdinalIgnoreCase);
                if(Field("Valid")?.Type!=JTokenType.Boolean) throw new FormatException();
                if(!(bool)Field("Valid") || (string)Field("ScoringVersion")!=CognitiveProtocolRegistry.ScoringVersion ||
                    Field("Level")?.Type!=JTokenType.Integer || string.IsNullOrEmpty((string)Field("InputMethod"))) continue;
                var number=Field("Score");
                if(number==null || (number.Type!=JTokenType.Float && number.Type!=JTokenType.Integer)) continue;
                float score=(float)number;
                if(!(score>=0 && score<=100)) continue;
                if(!DateTimeOffset.TryParse((string)(Field("EndedAtUtc")??Field("Date")),System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal,out var date)) throw new FormatException();
                string id=(string)Field("SessionId");
                if(string.IsNullOrWhiteSpace(id) || !seen.Add(id)) continue;
                rows.Add((game,date,score,(int)Field("Level"),(string)Field("InputMethod")));
            }
            return (bool?)page.GetValue("More",StringComparison.OrdinalIgnoreCase)==true &&
                Comparable(game).Count()<5;
        }

        IEnumerable<float> Comparable(int game)
        {
            var ordered=rows.Where(x=>x.game==game).OrderByDescending(x=>x.date).ToList();
            return ordered.Where(x=>x.level==ordered[0].level && x.input==ordered[0].input).Take(5).Select(x=>x.score);
        }
        public CognitiveProfile Profile()
        {
            var profile=new CognitiveProfile();
            foreach(int game in new[]{0,1,2,3,4,6})
            {
                var recent=Comparable(game).ToList();
                if(recent.Count>=3)profile.domains.Add(new CognitiveDomainScore{domain=RadarDomains[game],
                    score=V5Score.Median(recent),contributingSessions=recent.Count});
            }
            return profile;
        }
    }

    public static IEnumerator FetchRadar(string[] games,Func<bool> visible,Action<CognitiveProfile,string> done)
    {
        var account=PlayerIdentityService.Current;
        string owner=account.PlayerId,token=account.AccessToken,url=account.SessionApiBaseUrl;
        if(!account.IsReady || string.IsNullOrEmpty(owner) || string.IsNullOrEmpty(token) ||
            string.IsNullOrEmpty(url) || url!=PlayerIdentityService.ConfiguredApiBaseUrl)
        { done(null,"請先登入再同步"); yield break; }
        bool Current()=>account.IsReady && account.PlayerId==owner && account.AccessToken==token &&
            account.SessionApiBaseUrl==url && PlayerIdentityService.ConfiguredApiBaseUrl==url;
        var history=new RadarHistory();
        var pending=new List<int>{0,1,2,3,4,6};
        // Fetch the same newest-first pages used by the single-game history screen.
        // Never combine a partial cloud response with local copies of those sessions.
        float deadline=Time.realtimeSinceStartup+25f;
        for(int page=0;pending.Count>0;page++)
        {
            if(page>=12){done(null,"雲端紀錄不完整");yield break;}
            var requests=new Dictionary<int,UnityWebRequest>();
            try
            {
                foreach(int i in pending)
                {
                    var request=UnityWebRequest.Get(url+"/api/v1/player/game-history?game="+games[i]+"&scoringVersion=5.0.0&page="+page);
                    requests.Add(i,request);
                    request.timeout=15;
                    request.redirectLimit=0;
                    request.SetRequestHeader("Authorization","Bearer "+token);
                    request.SendWebRequest();
                }
                pending.Clear();
                foreach(var pair in requests)
                {
                    var request=pair.Value;
                    while(!request.isDone && visible() && Current() && Time.realtimeSinceStartup<deadline) yield return null;
                    if(!visible()) yield break;
                    if(!Current()){done(null,"登入狀態已變更");yield break;}
                    if(request.result!=UnityWebRequest.Result.Success)
                    {
                        done(null,request.responseCode==401?"請重新登入":request.responseCode==404?"雲端歷程尚未開放":"無法連線，請重試");
                        yield break;
                    }
                    try { if(history.ReadPage(pair.Key,request.downloadHandler.text)) pending.Add(pair.Key); }
                    catch(Exception){done(null,"雲端資料格式不符");yield break;}
                }
            }
            finally { foreach(var request in requests.Values) request.Dispose(); }
        }
        done(history.Profile(),null);
    }
    [Serializable] public class GameCount { public string gameCode; public int completed; }
    [Serializable] public class Point { public string date; public float score; }
    [Serializable] public class Cohort {
        public string status; public int ageMin,ageMax,minimumPlayers,players;
        public bool hasScore; public float score,median,percentile; public int[] bins;
    }
    [Serializable] public class Response {
        public int days,completed,activeDays7,level; public string scoringVersion,inputMethod,change;
        public string gameCode,startDate,endDate,dateBasis;
        public GameCount[] games; public Point[] trend; public Cohort cohort;
    }
    public static readonly string[] Codes={"STP","ORD","SUM","CRD","PIP","SUP","QIZ","GOP"};
    public static string RequestPath(int days, int game) =>
        "/api/v1/player/statistics?scoringVersion=5.0.0&days=" + days + "&gameCode=" + (game < 0 ? "" : Codes[game]);
    public static IEnumerator Fetch(int days,int game,Action<Response,string> completed)
    {
        var identity=PlayerIdentityService.Current;
        if(!identity.IsReady || string.IsNullOrEmpty(identity.AccessToken)){completed(null,"尚未完成玩家登入，請稍後重新整理。");yield break;}
        string owner=identity.PlayerId,token=identity.AccessToken;
        string baseUrl=PlayerPrefs.GetString(PlayerIdentityService.ApiBaseUrlPlayerPrefsKey,"https://staging-hello-8shi.encr.app").Trim().TrimEnd('/');
        string url=baseUrl+RequestPath(days,game);
        using(var request=UnityWebRequest.Get(url)){
            request.SetRequestHeader("Authorization","Bearer "+token);request.timeout=15;
            yield return request.SendWebRequest();
            if(identity.PlayerId!=owner || identity.AccessToken!=token){completed(null,"帳號已變更，請重新整理。");yield break;}
            if(request.result!=UnityWebRequest.Result.Success){
                string message=request.responseCode==401?"登入已過期，請重新登入。":request.responseCode==404?"雲端統計接口尚未部署。":"暫時無法取得雲端資料，請重新整理。";
                completed(null,message);yield break;
            }
            Response value=null;try{value=JsonUtility.FromJson<Response>(request.downloadHandler.text);}catch(Exception){ }
            if(value==null||value.games==null||value.trend==null||value.cohort==null||value.days!=days){completed(null,"雲端統計格式不完整，請稍後重試。");yield break;}
            if(value.scoringVersion!=CognitiveProtocolRegistry.ScoringVersion){completed(null,"雲端未提供 V5 統計");yield break;}
            completed(value,null);
        }
    }

}
