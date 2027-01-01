using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
public sealed partial class LTCMainPageTheme {
    System.Collections.IEnumerator ReturnToFriends(){
        yield return null;
        MeadowUI.Returning=false;
        games.gameObject.SetActive(false);
        profile.gameObject.SetActive(true);
        OpenFriends(profile,profile.Find("個人資料內容"));
    }
    Transform FriendSurface(string asset,Transform parent,string key,Color color,float x,float y,float xx,float yy){
        var prefab=Resources.Load<GameObject>("Social/"+asset);
        if(prefab){var instance=Instantiate(prefab,parent,false);instance.name=key;if(!instance.GetComponent<Image>())instance.AddComponent<Image>();}
        return Panel(parent,key,color,x,y,xx,yy);
    }
    [System.Serializable] class FriendRow { public string ID,Name,Status,Avatar; public bool Sharing,SharedWithMe; }
    [System.Serializable] class FriendList { public FriendRow[] Players; }
    [System.Serializable] class FriendNumbers { public int Completed,ActiveDays;public FriendDay[] Week; }
    [System.Serializable] class FriendDay{public string Date;public int Count;}
    [System.Serializable] class FriendCommand { public string ID,Action; }
    void FriendButton(Transform parent,string title,float x,float y,float xx,float yy,UnityEngine.Events.UnityAction action){
        var color=title=="接受"||title=="加好友"||title=="搜尋"?sage:
            title=="查看資料"||title=="單款遊戲表現"||title=="遊玩頻率"?blue:
            title=="確定移除"?rose:cream;
        var obj=Panel(parent,title,color,x,y,xx,yy);
        var btn=obj.gameObject.AddComponent<Button>();btn.targetGraphic=obj.GetComponent<Image>();btn.targetGraphic.raycastTarget=true;
        Label(obj,"Text",title,26,0,0,1,1).alignment=TextAlignmentOptions.Center;btn.onClick.AddListener(action);
    }
    Transform SocialPiece(Transform parent,string asset,float x,float y,float xx,float yy,UnityEngine.Events.UnityAction click=null){
        var go=new GameObject(asset,typeof(RectTransform),typeof(RawImage));go.transform.SetParent(parent,false);Place(go.transform,x,y,xx,yy);
        var image=go.GetComponent<RawImage>();image.texture=Resources.Load<Texture2D>("SocialArt/"+asset);image.raycastTarget=click!=null;
        if(click!=null){var button=go.AddComponent<Button>();button.targetGraphic=image;button.transition=Selectable.Transition.None;button.onClick.AddListener(click);}return go.transform;
    }
    void OpenFriends(Transform profile,Transform body){
        if(profile.Find("FriendOverlay"))return;
        var box=FriendSurface("FriendList",profile,"FriendOverlay",new Color(1,.96f,.85f),0,0,1,1);box.GetComponent<Image>().raycastTarget=true;
        box.gameObject.AddComponent<FriendNavigationVisibility>().Bind(navigation);
        SocialPiece(box,"SocialGarden",0,0,.244f,1);SocialPiece(box,"SocialCrown",.244f,.794f,1,1);SocialPiece(box,"SocialTabsPaper",.244f,.665f,1,.794f);SocialPiece(box,"SocialPaper",.244f,0,1,.665f);
        var input=Instantiate(body.Find("名稱輸入").gameObject,box).GetComponent<TMP_InputField>();
        input.onValueChanged=new TMP_InputField.OnChangeEvent();input.onEndEdit=new TMP_InputField.SubmitEvent();input.onSubmit=new TMP_InputField.SubmitEvent();input.text="";
        if(input.placeholder is TMP_Text hint)hint.text="完整姓名或玩家 ID";
        Place(input.transform,.27f,.53f,.65f,.645f);
        var status=Label(box,"Message","",24,.28f,.06f,.58f,.14f);
        var rows=Panel(box,"Rows",Color.clear,.254f,.17f,.973f,.65f);
        int mode=0;
        int version=0,page=0;FriendRow[] entries={};
        void Draw(){
            foreach(string key in new[]{"上一頁","下一頁"}){var t=box.Find(key);if(t){t.gameObject.SetActive(entries.Length>2);t.GetComponent<Button>().interactable=key=="上一頁"?page>0:(page+1)*2<entries.Length;}}
            for(int k=rows.childCount-1;k>=0;k--){var child=rows.GetChild(k);child.gameObject.SetActive(false);child.SetParent(null,false);Destroy(child.gameObject);}
            for(int i=page*2;i<entries.Length && i<page*2+2;i++){
                var f=entries[i];float top=1-(i%2)*.51f;
                var row=SocialPiece(rows,"SocialRowClean",0,top-.49f,1,top);
                var stamp=MeadowUI.AvatarFrame(row);
                
                var portrait=Panel(stamp,"寵物肖像",Color.clear,.04f,.02f,.96f,.98f);
                Portrait(portrait,string.IsNullOrEmpty(f.Avatar)?"cat":f.Avatar);
                void Card(){if(box.Find("PlayerCard"))return;var card=FriendSurface("PlayerCard",box,"PlayerCard",cream,.08f,.10f,.92f,.90f);card.GetComponent<Image>().raycastTarget=true;
                    var ribbon=Panel(card,"名片頁籤",sage,.055f,.80f,.48f,.96f);
                    Label(ribbon,"Heading","玩家名片",36,.07f,.04f,.96f,.96f).fontStyle=FontStyles.Bold;
                    var frame=Panel(card,"肖像框",blue,.07f,.505f,.245f,.775f);
                    Portrait(Panel(frame,"好友頭像",Color.white,.09f,.05f,.91f,.95f),string.IsNullOrEmpty(f.Avatar)?"cat":f.Avatar);
                    var name=Label(card,"Name",f.Name,34,.28f,.61f,.58f,.77f);name.richText=false;name.fontStyle=FontStyles.Bold;name.overflowMode=TextOverflowModes.Ellipsis;
                    Label(card,"Code","玩家 ID："+f.ID,27,.28f,.50f,.94f,.60f);
                    var summary=Label(card,"Stats",f.Status=="blocked"?"你已封鎖這位玩家":f.SharedWithMe?"正在讀取好友統計…":"對方分享後即可查看遊玩統計",28,.06f,.38f,.94f,.50f);
                    if(f.SharedWithMe){
                        StartCoroutine(FriendHttp(f.ID+"/statistics",null,(s,ok)=>{if(!summary)return;if(!ok){summary.text=s;return;}var n=JsonUtility.FromJson<FriendNumbers>(s);summary.text="近 30 天：完成 "+n.Completed+" 場遊戲　｜　遊玩 "+n.ActiveDays+" 天";DrawWeek(card,n.Week);}));
                        FriendButton(card,"單款遊戲表現",.60f,.59f,.95f,.74f,()=>OpenTrend(card,f.ID));
                    }
                    FriendButton(card,"更多",.54f,.79f,.71f,.95f,()=>{
                        if(card.Find("Options"))return;
                        var menu=Panel(card,"Options",cream,.15f,.16f,.85f,.83f);menu.GetComponent<Image>().raycastTarget=true;
                        void Confirm(string prompt,string action){
                            if(menu.Find("Confirm"))return;
                            var confirmation=Panel(menu,"Confirm",cream,0,0,1,1);confirmation.GetComponent<Image>().raycastTarget=true;
                            Label(confirmation,"Prompt",prompt,26,.06f,.44f,.94f,.91f).richText=false;
                            FriendButton(confirmation,"取消",.07f,.09f,.46f,.36f,()=>Destroy(confirmation.gameObject));
                            FriendButton(confirmation,"確定",.54f,.09f,.93f,.36f,()=>{Destroy(card.gameObject);Act(action);});
                        }
                        if(f.Status=="friend"){
                            FriendButton(menu,f.Sharing?"停止分享我的統計":"分享我的統計",.08f,.72f,.92f,.92f,()=>{
                                if(f.Sharing){Destroy(card.gameObject);Act("unshare");}
                                else Confirm("允許這位好友查看你的遊玩場次與遊戲分數趨勢？","share");
                            });
                            FriendButton(menu,"移除好友",.08f,.50f,.92f,.69f,()=>Confirm("確定移除 "+f.Name+"？","remove"));
                        }
                        FriendButton(menu,f.Status=="blocked"?"解除封鎖":"封鎖玩家",.08f,.28f,.92f,.47f,()=>{
                            if(f.Status=="blocked"){Destroy(card.gameObject);Act("unblock");}
                            else Confirm("封鎖後會移除好友關係，並停止雙方的遊玩統計分享。","block");
                        });
                        FriendButton(menu,"返回",.08f,.06f,.92f,.25f,()=>Destroy(menu.gameObject));
                    });
                    FriendButton(card,"返回",.73f,.78f,.94f,.95f,()=>Destroy(card.gameObject));}
                var label=Label(row,"Player",f.Name,26,.02f,0,.43f,1);label.richText=false;label.raycastTarget=true;var open=label.gameObject.AddComponent<Button>();open.targetGraphic=label;open.onClick.AddListener(Card);
                void Act(string action){Request("action",JsonUtility.ToJson(new FriendCommand{ID=f.ID,Action=action}),_=>Load());}
                SocialPiece(row,"FriendView",.46f,.20f,f.Status=="friend"?.70f:.65f,.80f,Card);
                if(f.Status=="friend")FriendButton(row,"拜訪花園",.71f,.20f,.97f,.80f,()=>{
                   if(mode!=0){Request("?name=",null,s=>{var all=JsonUtility.FromJson<FriendList>(s).Players.Where(v=>v.Status=="friend").ToArray();int pos=System.Array.FindIndex(all,v=>v.ID==f.ID);if(pos>=0)MeadowUI.Garden(all.Select(v=>v.ID).ToArray(),all.Select(v=>v.Name).ToArray(),pos);});return;}
                   var friends=entries.Where(v=>v.Status=="friend").ToArray();
                   MeadowUI.Garden(friends.Select(v=>v.ID).ToArray(),friends.Select(v=>v.Name).ToArray(),System.Array.IndexOf(friends,f));
                });
                if(f.Status=="received")FriendButton(row,"接受",.64f,.06f,.78f,.94f,()=>Act("accept"));
                Place(label.transform,.20f,.49f,.45f,.92f);label.fontSize=38;Label(row,"ID",f.ID,27,.20f,.12f,.45f,.49f);label.fontStyle=FontStyles.Bold;label.overflowMode=TextOverflowModes.Ellipsis;
                if(f.Status=="blocked")Label(row,"Blocked","已封鎖",26,.78f,.16f,.99f,.84f);
                else if(f.Status!="friend")FriendButton(row,f.Status=="none"?"加好友":f.Status=="sent"?"撤回":"拒絕",.79f,.06f,.99f,.94f,()=>Act(f.Status=="none"?"invite":"remove"));
            }
        }
        void Request(string suffix,string json,System.Action<string> done){int serial=++version;status.text="讀取中…";StartCoroutine(FriendHttp(suffix,json,(s,ok)=>{if(!box||serial!=version)return;if(ok)done(s);else status.text=s;}));}
        void Load(){string q=mode==2?input.text.Trim():"";Request("?name="+UnityEngine.Networking.UnityWebRequest.EscapeURL(q),null,s=>{entries=(JsonUtility.FromJson<FriendList>(s).Players??new FriendRow[0]).Where(f=>mode==0?(f.Status=="friend"||f.Status=="blocked"):mode==1?(f.Status=="received"||f.Status=="sent"):true).ToArray();page=0;Draw();status.text=entries.Length==0?(mode==0?"目前還沒有好友":mode==1?"目前沒有邀請":"找不到這位玩家"):"共 "+entries.Length+" 位玩家";});}
        FriendButton(box,"搜尋",.66f,.53f,.78f,.645f,()=>{if(string.IsNullOrWhiteSpace(input.text)){status.text="請輸入姓名或玩家 ID";return;}mode=2;Load();});
        FriendButton(box,"邀請",.80f,.53f,.95f,.645f,()=>{mode=1;input.text="";Load();});
        FriendButton(box,"上一頁",.60f,.02f,.76f,.13f,()=>{if(page>0){page--;Draw();}});
        FriendButton(box,"下一頁",.78f,.02f,.94f,.13f,()=>{if((page+1)*2<entries.Length){page++;Draw();}});
        Transform board=null;
        void Mode(int value){mode=value;page=0;version++;entries=new FriendRow[0];input.text="";bool search=value==2;input.gameObject.SetActive(search);box.Find("搜尋").gameObject.SetActive(search);box.Find("邀請").gameObject.SetActive(search);
            if(board){board.gameObject.SetActive(false);Destroy(board.gameObject);}rows.gameObject.SetActive(value!=3);status.gameObject.SetActive(value!=3);
            foreach(var key in new[]{"我的好友","好友排行","搜尋玩家"}){
                var tab=box.Find(key);bool selected=key==(search?"搜尋玩家":value==3?"好友排行":"我的好友");
                tab.GetComponent<RawImage>().texture=Resources.Load<Texture2D>("SocialArt/"+(selected?"SocialTabActive":"SocialTabIdle"));
                var caption=tab.Find("Text").GetComponent<TMP_Text>();caption.color=selected?Color.white:ink;caption.fontStyle=FontStyles.Bold;
            }
            Place(rows,.254f,.17f,.973f,search?.52f:.65f);Draw();if(value==3){board=MeadowUI.Ranking(box);return;}if(search)status.text="輸入姓名或玩家 ID";else Load();}
        MeadowUI.Back(box,()=>Destroy(box.gameObject));
        void ArtTab(string title,float x,float xx,int value){
            var tab=SocialPiece(box,"SocialTabIdle",x,.671f,xx,.794f,()=>Mode(value));tab.name=title;
            var text=Label(tab,"Text",title,39,.16f,.03f,.98f,.94f);text.alignment=TextAlignmentOptions.Center;
        }
        ArtTab("我的好友",.254f,.487f,0);
        ArtTab("好友排行",.487f,.72f,3);
        ArtTab("搜尋玩家",.72f,.953f,2);Mode(0);
    }
    [System.Serializable] class FriendPoint{public string date;public float score;}
    [System.Serializable] class FriendTrendResult{public string Start,End,ScoringVersion;public FriendPoint[] Points;}
    void OpenTrend(Transform card,string id){
        if(card.Find("Trend"))return;var t=FriendSurface("GameChart",card,"Trend",cream,0,0,1,1);t.GetComponent<Image>().raycastTarget=true;
        int game=0,range=1,serial=0;string[] codes={"stp","ord","sum","pip","crd","gop","sup","qiz"},names={"顏色文字判斷","數字由小到大","數字加總","旋轉接水管","翻牌記憶","地鼠反應","超市購物","生活常識"};int[] days={7,30,90};
        var heading=Label(t,"Heading","",28,.05f,.78f,.67f,.97f);var dates=Label(t,"Dates","",22,.07f,.02f,.96f,.13f);
        Panel(t,"圖表紙面",new Color(.98f,.98f,.91f),.045f,.12f,.96f,.60f).GetComponent<Image>().raycastTarget=false;
        var plot=new GameObject("表現趨勢",typeof(RectTransform),typeof(CognitiveTrendChartGraphic));plot.transform.SetParent(t,false);Place(plot.transform,.09f,.15f,.94f,.58f);var chart=plot.GetComponent<CognitiveTrendChartGraphic>();chart.raycastTarget=false;
        void LoadTrend(){int seq=++serial;int d=days[range];heading.text=names[game]+"｜近 "+d+" 天";dates.text="讀取中…";chart.SetValues(null,ink);
            StartCoroutine(FriendHttp(id+"/trend?scoringVersion=5.0.0&gameCode="+codes[game]+"&days="+d,null,(s,ok)=>{if(!t||seq!=serial)return;if(!ok){dates.text=s;return;}
                var result=JsonUtility.FromJson<FriendTrendResult>(s);if(result?.ScoringVersion!="5.0.0"){dates.text="尚無 V5 好友趨勢";return;}var v=Enumerable.Repeat(float.NaN,d).ToArray();var start=System.DateTime.ParseExact(result.Start,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
                foreach(var p in result.Points??new FriendPoint[0]){int i=(System.DateTime.ParseExact(p.date,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture)-start).Days;if(i>=0&&i<d)v[i]=p.score;}
                chart.SetValues(v,ink);dates.text=result.Start+" ～ "+result.End+(v.All(float.IsNaN)?"　無有效分數":"　V5 每日表現（0–100）");}));}
        FriendButton(t,"遊玩頻率",.70f,.80f,.97f,.96f,()=>Destroy(t.gameObject));FriendButton(t,"切換遊戲",.05f,.61f,.44f,.76f,()=>{game=(game+1)%codes.Length;LoadTrend();});FriendButton(t,"切換天數",.52f,.61f,.92f,.76f,()=>{range=(range+1)%3;LoadTrend();});LoadTrend();
    }
    void DrawWeek(Transform card,FriendDay[] days){
        Label(card,"ChartTitle","近 7 天｜每日完成場次",25,.06f,.29f,.94f,.39f);
        if(days==null||days.Length!=7){Label(card,"Unavailable","暫無每日資料",24,.06f,.10f,.9f,.25f);return;}
        int max=Mathf.Max(1,days.Max(d=>d.Count));
        for(int i=0;i<7;i++){float x=.055f+i*.129f;float h=.12f*days[i].Count/max;
            if(h>0)Panel(card,"Bar"+i,sage,x+.018f,.10f,x+.092f,.10f+h);
            Label(card,"Count"+i,days[i].Count.ToString(),22,x,.10f+h,x+.11f,.18f+h).alignment=TextAlignmentOptions.Center;
            Label(card,"Date"+i,days[i].Date,21,x,.012f,x+.11f,.10f).alignment=TextAlignmentOptions.Center;}
    }
    System.Collections.IEnumerator FriendHttp(string suffix,string json,System.Action<string,bool> cb){
        var identity=LTC.Identity.PlayerIdentityService.Current;if(!identity.IsReady){cb("請先登入",false);yield break;}var token=identity.AccessToken;
        var baseUrl=identity.SessionApiBaseUrl;
        var url=baseUrl+(suffix=="avatar"?"/api/v1/player":"/api/v1/friends")+(suffix.StartsWith("?")?"":"/")+suffix;
        using(var r=new UnityEngine.Networking.UnityWebRequest(url,json==null?"GET":"POST")){
            r.downloadHandler=new UnityEngine.Networking.DownloadHandlerBuffer();if(json!=null){r.uploadHandler=new UnityEngine.Networking.UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(json));r.SetRequestHeader("Content-Type","application/json");}
            r.SetRequestHeader("Authorization","Bearer "+token);r.timeout=15;r.redirectLimit=0;yield return r.SendWebRequest();
            if(!identity.IsReady||identity.AccessToken!=token||identity.SessionApiBaseUrl!=baseUrl){cb("已切換帳號，請重新查詢",false);yield break;}
            bool ok=r.result==UnityEngine.Networking.UnityWebRequest.Result.Success;
            cb(ok?r.downloadHandler.text:r.responseCode==403?"對方尚未分享遊玩統計":"操作未完成，請重新查詢或確認登入狀態",ok);
        }
    }
}
