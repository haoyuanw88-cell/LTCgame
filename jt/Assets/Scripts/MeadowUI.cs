using UnityEngine;
using UnityEngine.UI;
using System.Linq;
using System.Collections;
using LTCCognitiveAssessment;
using UnityEngine.Networking;

public class MeadowUI : MonoBehaviour {
 static Color ink=new Color32(73,42,22,255), cream=new Color32(255,249,234,255), green=new Color32(91,128,32,255), gold=new Color32(255,227,143,255);
 static Sprite skin;
 static Font font;
 static RectTransform R(Transform p,string name,float x,float y,float w,float h){
  var r=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();r.SetParent(p,false);
  r.anchorMin=new Vector2(x,1-y-h);r.anchorMax=new Vector2(x+w,1-y);r.offsetMin=r.offsetMax=Vector2.zero;return r;
 }
 static RectTransform Box(Transform p,float x,float y,float w,float h,Color c){
  if(!skin){
   var t=new Texture2D(80,80,TextureFormat.RGBA32,false);t.wrapMode=TextureWrapMode.Clamp;
   for(int a=0;a<80;a++)for(int b=0;b<80;b++){
    float d=new Vector2(Mathf.Max(0,Mathf.Abs(a-39.5f)-5),Mathf.Max(0,Mathf.Abs(b-39.5f)-5)).magnitude;
    var v=Color.Lerp(Color.white,new Color(.43f,.30f,.21f),Mathf.Clamp01(d-30));v.a=Mathf.Clamp01(34-d);t.SetPixel(a,b,v);
   }t.Apply();skin=Sprite.Create(t,new Rect(0,0,80,80),Vector2.one*.5f,100,0,SpriteMeshType.FullRect,Vector4.one*38);
  }
  var r=R(p,"Card",x,y,w,h);var im=r.gameObject.AddComponent<Image>();im.sprite=skin;im.type=Image.Type.Sliced;im.color=c;return r;
 }
 static Text T(Transform p,string s,float x,float y,float w,float h,int size=38){
  var t=R(p,"Caption",x,y,w,h).gameObject.AddComponent<Text>();if(!font)font=Resources.Load<Font>("SocialArt/RecapFont");
  t.font=font;t.supportRichText=false;t.text=s;t.color=ink;t.alignment=TextAnchor.MiddleCenter;t.fontStyle=FontStyle.Bold;t.resizeTextForBestFit=true;t.resizeTextMinSize=14;t.resizeTextMaxSize=size;t.fontSize=size;t.raycastTarget=false;return t;
 }
 static Button B(Transform p,string s,float x,float y,float w,float h,UnityEngine.Events.UnityAction act,bool primary=false){
  var r=Box(p,x,y,w,h,primary?green:gold);r.name=s;var b=r.gameObject.AddComponent<Button>();b.targetGraphic=r.GetComponent<Image>();b.onClick.AddListener(act);
  var t=T(r,s,.045f,.06f,.91f,.88f);if(primary)t.color=Color.white;return b;
 }
 static void Art(Transform p,int i,float x,float y,float w,float h){
  var a=R(p,"Art",x,y,w,h).gameObject.AddComponent<RawImage>();a.raycastTarget=false;a.texture=Resources.Load<Texture2D>("SocialArt/"+(i<0?"Meadow":"Recap"));
  if(i<0)return;
  a.uvRect=new[]{new Rect(.1f,.53f,.34f,.43f),new Rect(.55f,.53f,.35f,.41f),new Rect(.1f,.065f,.29f,.405f),new Rect(.42f,.19f,.53f,.19f)}[i];
  var fit=a.gameObject.AddComponent<AspectRatioFitter>();fit.aspectMode=AspectRatioFitter.AspectMode.FitInParent;var holder=R(p,"Frame",x,y,w,h);a.transform.SetParent(holder,false);fit.aspectRatio=a.uvRect.width/a.uvRect.height;
 }
 static void Title(Transform p,string s){Art(p,3,.25f,0,.5f,.205f);T(p,s,.315f,.045f,.37f,.12f,54);}
 static MeadowUI Open(string name){
  var r=R(null,name,0,0,1,1);var c=r.gameObject.AddComponent<Canvas>();c.renderMode=RenderMode.ScreenSpaceOverlay;c.sortingOrder=32767;
  var sc=r.gameObject.AddComponent<CanvasScaler>();sc.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;sc.referenceResolution=new Vector2(1366,768);sc.matchWidthOrHeight=.5f;
  r.gameObject.AddComponent<GraphicRaycaster>();R(r,"Block",0,0,1,1).gameObject.AddComponent<Image>().color=Color.black;Art(r,-1,0,0,1,1);return r.gameObject.AddComponent<MeadowUI>();
 }
 public static void Pause(CognitiveGamePauseMenu menu){
  var p=menu.pausePanel;foreach(Transform child in p.transform)child.gameObject.SetActive(false);
  var bg=p.GetComponent<Image>();if(bg){bg.sprite=null;bg.color=new Color(0,0,0,.54f);}
  var root=R(p.transform,"MeadowPause",0,0,1,1);Box(root,.085f,.105f,.83f,.82f,cream);Title(root,"遊戲暫停");
  Art(root,0,.105f,.24f,.27f,.56f);
  T(root,menu.resumeKeepsProgress?"繼續後會保留目前進度。\n返回主頁不儲存這一局。":"繼續後會換一道同難度的題目，\n時間回到上一題結束時。",.36f,.24f,.52f,.24f,37);
  B(root,"繼續遊戲",.37f,.51f,.5f,.155f,menu.ResumeGame,true);
  var settings=B(root,"設定",.37f,.70f,.235f,.135f,()=>{});
  B(root,"返回主頁",.62f,.70f,.25f,.135f,menu.ReturnHomeWithoutSaving);
  LTCGameSettingsPanel.AttachToPause(p,root.gameObject,settings);
 }
 public static readonly string[] Codes={"STP","ORD","SUM","GOP","CRD","PIP","SUP","QIZ"};
 static readonly string[] Names={"顏色文字判斷","數字由小到大","數字組合加總","手勢打地鼠","翻牌記憶","旋轉接水管","超市採購","文字判斷"};
 public static void Celebrate(string title, string detail, System.Action finish){
  var ui=Open("ClearCelebration");
  var p=ui.transform;
  p.Find("Art").gameObject.SetActive(false);
  p.Find("Block").GetComponent<Image>().color=new Color(0,0,0,.04f);
  var ribbon=Box(p,.23f,.035f,.54f,.145f,cream);
  foreach(float x in new[]{.06f,.94f})
   T(ribbon,"★",x-.045f,.18f,.09f,.64f,54).color=new Color32(217,134,26,255);
  T(ribbon,title,.11f,.04f,.78f,.53f,46).color=green;
  T(ribbon,detail,.11f,.57f,.78f,.37f,30);
  ui.StartCoroutine(ui.HoldVictory(ribbon,finish));
 }
 IEnumerator HoldVictory(RectTransform ribbon,System.Action finish){
  for(float t=0;t<.24f;t+=Time.unscaledDeltaTime){
   ribbon.localScale=Vector3.one*Mathf.SmoothStep(.86f,1,t/.24f);
   yield return null;
  }
  ribbon.localScale=Vector3.one;
  yield return new WaitForSecondsRealtime(1.65f);
  Destroy(gameObject);
  finish();
 }
 string rewardSession,summaryPrefix;
 Text rewardLabel;
 void OnDestroy(){CognitiveApiUploader.RewardConfirmed-=OnReceipt;}
 void OnReceipt(string session,int coins){
  if(rewardLabel && session==rewardSession)rewardLabel.text=summaryPrefix+"金幣 +"+coins+"（已入帳）";
 }
 static MeadowUI ResultPaper(string title,string subtitle,out RectTransform left,out RectTransform right){
  var ui=Open("MeadowResult");var p=ui.transform;
  Box(p,.064f,.077f,.872f,.86f,cream);
  Art(p,0,.071f,.084f,.156f,.172f);
  T(p,title,.22f,.09f,.56f,.10f,55);
  ui.rewardLabel=T(p,subtitle,.19f,.19f,.54f,.058f,30);
  ui.rewardLabel.color=green;
  left=Box(p,.101f,.273f,.456f,.487f,new Color32(236,241,215,255));
  right=Box(p,.574f,.273f,.325f,.487f,new Color32(253,235,195,255));
  return ui;
 }
 static void Stat(Transform parent,int index,string label,string value){
  var row=Box(parent,.05f,.275f+index*.224f,.90f,.19f,cream);
  T(row,label,.02f,.06f,.49f,.88f,30);
  T(row,value,.52f,.06f,.46f,.88f,34).color=green;
 }
 public static GameObject RushResult(LTCChallengeRun run,string key,UnityEngine.Events.UnityAction replay,UnityEngine.Events.UnityAction home){
  var ui=ResultPaper("挑戰 RUSH","挑戰結束",out var left,out var right);
  T(left,$"本次積分　{run.Score:N0}",.04f,.018f,.92f,.237f,48).color=green;
  Stat(left,0,"完成關卡",run.Cleared+" 關");
  Stat(left,1,"最長連擊",run.BestStreak+" 次");
  Stat(left,2,"挑戰正確率",$"{100f*run.Cleared/Mathf.Max(1,run.Attempts):0.#}%");
  T(right,"個人紀錄",.05f,.02f,.9f,.23f,38);
  Stat(right,0,"V5 最佳",LTCChallengeScores.Best(key).ToString("N0"));
  Stat(right,1,"舊版最佳",LTCChallengeScores.LegacyBest(key).ToString("N0"));
  Stat(right,2,"擊倒／倍率",$"{run.Defeated} ／ ×{run.BestMultiplier:0.0}");
  B(ui.transform,"返回主頁",.18f,.792f,.30f,.11f,home);
  B(ui.transform,"再挑戰一次",.52f,.792f,.30f,.11f,replay,true);
  return ui.gameObject;
 }
 public static void Result(int game,string summary,CognitiveGameResult data,int tier,params string[] items){
  var ui=ResultPaper(Names[game]+(tier>0?$"　·　第 {tier} 關":""),summary,out var left,out var right);
  var p=ui.transform;
  if(data!=null && data.requiresReceipt){
   ui.rewardSession=data.localSessionId;
   int coin=summary.IndexOf("金幣",System.StringComparison.Ordinal);
   ui.summaryPrefix=coin<0?"":summary.Substring(0,coin);
   ui.rewardLabel.text=ui.summaryPrefix+"預估金幣 +"+data.coins+"（待同步）";
   CognitiveApiUploader.RewardConfirmed+=ui.OnReceipt;
   if(data.credited)ui.OnReceipt(data.localSessionId,data.coins);
  }
  T(left,data?.ScoreLabel??"練習完成",.04f,.018f,.92f,.237f,48).color=green;
  var stats=items.Take(3).ToArray();
  if(game==3&&items.Length>=5)stats[2]=items[4];
  for(int i=0;i<stats.Length;i++){
   var split=stats[i].Split('|')[0].Split('　');
   Stat(left,i,split[0],split.Length>1?split[1]:"—");
  }
  ui.Board(R(right,"Rank",.045f,.055f,.91f,.89f),game,tier,true);
  B(p,"查看表現",.738f,.124f,.154f,.095f,()=>ui.Details(game,data,items));
  void Go(UnityEngine.Events.UnityAction action){
   if(!ui || !ui.gameObject.activeSelf)return;
   ui.gameObject.SetActive(false);Destroy(ui.gameObject);Time.timeScale=1;action();
  }
  UnityEngine.Events.UnityAction menu=null,next=null,replay=()=>LTC.Mobile.LTCSceneLoader.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
  if(game==5){
   var levels=Object.FindAnyObjectByType<PipeLevelSelection>();
   if(levels){menu=levels.Open;replay=levels.ReplayLevel;if(levels.HasNext)next=levels.PlayNextLevel;}
  }else if(game==4){
   var levels=Object.FindAnyObjectByType<CardLevelSelection>();
   if(levels){menu=levels.Open;replay=levels.ReplayLevel;if(levels.HasNext)next=levels.PlayNextLevel;}
  }else if(game==6){
   var levels=Object.FindAnyObjectByType<SupermarketLevelSelection>();
   if(levels){menu=levels.Open;replay=levels.ReplayLevel;if(levels.HasNext)next=levels.PlayNextLevel;}
  }
  int count=2+(menu!=null?1:0)+(next!=null?1:0);
  float width=.816f/count;
  int pos=0;
  void Option(string label,UnityEngine.Events.UnityAction action,bool primary=false){
   B(p,label,.101f+pos++*width,.792f,width-.018f,.11f,()=>Go(action),primary);
  }
  Option("返回主頁",()=>LTC.Mobile.LTCSceneLoader.LoadScene("GameScene"));
  if(menu!=null)Option("關卡選單",menu);
  Option(menu==null?"再玩一次":"重玩本關",replay,next==null);
  if(next!=null)Option("下一關",next,true);
 }
 void Details(int game,CognitiveGameResult data,string[] items){
  var p=R(transform,"Details",0,0,1,1);p.gameObject.AddComponent<Image>().color=cream;
  var atlas=Resources.Load<Texture2D>("SocialArt/DetailsAtlas");
  RawImage Slice(string name,float x,float y,float w,float h,float sx,float sy,float sw,float sh){
   var a=R(p,name,x/1672,y/941,w/1672,h/941).gameObject.AddComponent<RawImage>();
   a.texture=atlas;a.uvRect=new Rect(sx/1672,1-(sy+sh)/941,sw/1672,sh/941);a.raycastTarget=false;return a;
  }
  Slice("Sky",0,0,1672,172,0,0,1672,172);
  Slice("Paper",0,172,1672,704,415,187,70,70);
  Slice("Left",0,172,158,119,0,172,158,119);
  Slice("Left",0,291,78,559,0,291,78,559);
  Slice("Right",1608,172,64,678,1608,172,64,678);
  Slice("Grass",0,850,1672,91,0,850,1672,91);
  Box(p,.046f,.31f,.455f,.61f,cream);
  Button Hit(string label,float x,float y,float w,float h,UnityEngine.Events.UnityAction fn){
   var r=R(p,label,x/1672,y/941,w/1672,h/941);var im=r.gameObject.AddComponent<Image>();im.color=Color.clear;
   var b=r.gameObject.AddComponent<Button>();b.targetGraphic=im;b.onClick.AddListener(fn);return b;
  }
  Hit("返回結算",19,16,340,116,()=>Destroy(p.gameObject));
  if(game==0)Slice("Game",510,172,661,102,510,172,661,102);
  else T(Box(p,.32f,.195f,.36f,.10f,green),Names[game],0,0,1,1,44).color=Color.white;
  var right=Box(p,.512f,.31f,.446f,.61f,new Color32(239,245,211,255));
  var title=T(Box(right,.045f,.04f,.91f,.17f,green),"",.03f,0,.94f,1,38);
  title.color=Color.white;
  var desc=T(right,"",.062f,.228f,.876f,.53f,32);
  desc.alignment=TextAnchor.MiddleLeft;
  desc.resizeTextMinSize=26;
  desc.horizontalOverflow=HorizontalWrapMode.Wrap;
  desc.verticalOverflow=VerticalWrapMode.Truncate;
  desc.fontStyle=FontStyle.Normal;
  desc.lineSpacing=1.12f;
  var list=items.ToList();
  if((game==1 || game==2) && data!=null){
   string[] codes={"otp","oci","oer","ocm","ort","sur","sor","sfr","sft","sem"};
   string[] labels={"每格耗時","連對間隔","順序錯誤率","每分鐘答對","修正時間","取消次數","超標率","一次完成率","首次操作","多用步數"};
   for(int i=codes.Length-1;i>=0;i--){
    var metric=data.metrics.Find(m=>m.key==codes[i]);
    if(metric==null) continue;
    string value=metric.unit=="ms"?(metric.value/1000f).ToString("0.00")+" 秒":
     metric.value.ToString("0.#")+(metric.unit=="percent"?"%":metric.key=="sem"?" 步":metric.key=="ocm"?" 格":" 次");
    list.Add(labels[i]+"　"+value+"|"+metric.description);
   }
  }
  if(game==0 && data!=null){
   var low=data.metrics.Find(m=>m.key=="low_interference_median_rt");
   var high=data.metrics.Find(m=>m.key=="high_interference_median_rt");
   var diff=low!=null&&high!=null&&low.value>0&&high.value>0?(data.conditionEffectMs/1000f).ToString("0.00")+" 秒":"—";
   list.Add("正答中位數差　"+diff+"|高干擾減低干擾，只看有效答對題。各組時間排序後取中間值，可減少偶爾慢一題的影響。");
  }
  if(data!=null){
   string[] rules={
    "正確 60%、速度 25%、穩定 15%。",
    "順序正確 45%、每格速度 30%、完成步驟 25%。",
    "完成 40%、步數效率 35%、未超額 15%、速度 10%。",
    "目標命中 40%、出手準確 25%、速度 20%、避開炸彈 15%。",
    "配對 40%、已知位置記憶 35%、完成 15%、速度 10%。",
    "接通 40%、最少步數與實際步數比 40%、速度 20%。",
    "完成 45%、購買正確 45%、每件速度 10%。",
    "正答 70%、無提示正答 20%、已答 10%。"};
   list.Add("V5 表現　"+(data.hasScore?$"{data.performanceScore:0.#} 分":"—")+"|"+rules[game]+
    (data.eligibleForTrend?"僅供同款同關比較。":"資料不足或未通過品質檢查，不納入趨勢。"));
  }
  var main=game==0&&items.Length>=6?list.Skip(2).Take(4).ToList():list.Take(4).ToList();
  if(game==2 && data!=null) main=items.Take(3).Concat(new[]{list.Last()}).ToList();
  var ordered=main.Concat(list.Except(main).Reverse()).ToList();
  int page=0,revision=0;
  string formula="",key="";
  string[] guidance={
   "字義和墨色衝突時，可能需要更多時間。比較高低干擾時，也要一起看答對率。",
   "關數多，總時間也會變長。請比較同難度、相同完成關數的時間與錯誤。",
   "同樣答對，可能用了不同步數。一起看完成率和最少步數達成率，才知道有沒有少走彎路。",
   "只看命中次數，容易忽略出手多寡。請搭配漏掉和誤抓次數一起看。",
   "牌數會影響配對難度。只比較同關勝局，並一起看失誤與翻牌時間。",
   "步數少不一定用時短。請比較相同關卡，分開看操作和思考花費的時間。",
   "同一關先比較買齊的件數和錯買次數，再看用時。",
   "提示能協助理解。比較相近題組的答對數與無提示答對數。"};
  bool reading=false;
  Button why=null;
  void Show(string header,string body){
   revision++;
   if(header!=key&&header!="解讀依據"){
    reading=true;
    if(why)why.GetComponentInChildren<Text>().text="計算方式";
   }
   title.text=header;
   desc.text=body;
  }
  why=B(right,"為何這樣算",.035f,.78f,.45f,.18f,()=>{},false);
  why.onClick.AddListener(()=>{
   reading=!reading;
   Show(reading?"解讀依據":key,reading?guidance[game]:formula);
   why.GetComponentInChildren<Text>().text=reading?"計算方式":"為何這樣算";
  });
  var holder=R(p,"Metrics",0,0,1,1);
  var more=B(right,game<3?"V5 表現 ›":"更多表現 ›",.51f,.78f,.455f,.18f,()=>{},true);
  more.gameObject.SetActive(ordered.Count>4);
  void Draw(){
   foreach(Transform c in holder){c.gameObject.SetActive(false);Destroy(c.gameObject);}
   var rows=ordered.Skip(page*4).Take(4).ToArray();
   more.GetComponentInChildren<Text>().text=(page+1)*4>=ordered.Count?"‹ 返回數值":game<2&&page==0?"V5 表現 ›":"更多表現 ›";
   System.Action reset=null;
   for(int i=0;i<rows.Length;i++){
    var parts=rows[i].Split('|');var pair=parts[0].Split('　');string k=pair[0],v=pair.Length>1?pair[1]:"";
    if(k=="正確率")k="答題正確率";
    var row=B(holder,"",.059f,.34f+i*.132f,.429f,.116f,()=>{});row.name=parts[0];
    var im=row.GetComponent<Image>();im.color=cream;
    T(row.transform,k,.025f,.05f,v==""?.95f:.55f,.90f,38);
    if(v!=""){T(row.transform,"│",.56f,.09f,.05f,.82f,37).color=new Color(.75f,.51f,.30f);T(row.transform,v,.61f,.05f,.346f,.90f,39).color=green;}
    var arrow=T(row.transform,"›",.94f,.02f,.055f,.94f,40);
    row.onClick.AddListener(()=>{reset?.Invoke();im.color=gold;arrow.color=ink;reset=()=>{im.color=cream;arrow.color=Color.clear;};
     key=k;formula=parts.Length>1?parts[1]:"本局未提供說明。";
     reading=false;why.GetComponentInChildren<Text>().text="為何這樣算";
     Show(key,formula);});
    arrow.color=Color.clear;if(i==0)row.onClick.Invoke();
   }
  }
  more.onClick.AddListener(()=>{page=(page+1)*4>=ordered.Count?0:page+1;Draw();});Draw();
  B(p,"研究依據",.068f,.197f,.22f,.096f,()=>Show("研究與限制",game==0?"參考 Stroop 干擾研究（Scarpina 等，2017）。本遊戲是改編版，不能用來診斷。":"速度與正確率可能互相影響（Heitz，2014）。遊戲數值不是臨床量表。"));
  var advice=B(p,"本機分析",.716f,.197f,.22f,.096f,()=>{});
  advice.onClick.AddListener(()=>{
   if(data!=null&&!data.eligibleForTrend){Show("本機提示","本局未通過品質檢查，不做分析。");return;}
   Show("本機分析中",guidance[game]);
   int ticket=revision;
   advice.interactable=false;
   StartCoroutine(LocalAdvice(game,items,index=>{
    if(!advice)return;
    advice.interactable=true;
    if(ticket!=revision)return;
    if(index<0)Show("離線提示",guidance[game]);
    else {
     var fields=items[index].Split('|');
     Show("本機 AI 提醒",fields[0]+"。"+fields[1]);
    }
   }));
  });
 }
 [System.Serializable] class LocalReply {public string response;}
 IEnumerator LocalAdvice(int game,string[] items,System.Action<int> done){
  int choice=-1;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
  // Only allow the local model to choose a measured field, never display free text.
  var options=items.Select((s,i)=>i+":"+s.Split('|')[0]).ToArray();
  var prompt="請根據本局"+Names[game]+"數值，優先挑選最值得複習的錯誤或效率指標，略過缺值。只回傳該項索引整數。"+string.Join("；",options);
  string model=LTCOllamaBootstrap.SelectedModelName;
  var readiness=LTCOllamaBootstrap.WaitUntilReadyAsync(model);
  yield return new WaitUntil(()=>readiness.IsCompleted);
  if(!readiness.Result){done(choice);yield break;}
  var json=JsonUtility.ToJson(new LocalQuery{model=model,prompt=prompt});
  using(var req=new UnityWebRequest(LTCOllamaBootstrap.ApiUrl(model,"generate"),"POST")){
   req.uploadHandler=new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(json));
   req.downloadHandler=new DownloadHandlerBuffer();req.SetRequestHeader("Content-Type","application/json");
   req.timeout=15;req.redirectLimit=0;
   yield return req.SendWebRequest();
   if(req.result==UnityWebRequest.Result.Success){
    try{
     var answer=JsonUtility.FromJson<LocalReply>(req.downloadHandler.text);
     if(answer!=null&&int.TryParse(answer.response,out int n)&&n>=0&&n<items.Length&&items[n].Contains("|")&&!options[n].Contains("—"))choice=n;
    }catch(System.ArgumentException){}
   }
  }
#else
  yield return null;
#endif
  done(choice);
 }
 [System.Serializable] class LocalQuery {public string model;public bool stream=false;public string prompt;}
 [System.Serializable] public class Row {public string ID,Name,Avatar; public int Score; public bool Mine;}
 [System.Serializable] public class Reply {public string ScoringVersion;public Row[] Players;public string[] Pets;public CloudPlacement[] Placements;}
 IEnumerator Fetch(string path,System.Action<Reply> done,Text status,string fallback="",Button retry=null){
  var id=LTC.Identity.PlayerIdentityService.Current;if(!id.IsReady){if(retry)retry.interactable=true;status.text=fallback+"\n登入後即可查看";yield break;}
  var token=id.AccessToken;
  using(var req=UnityWebRequest.Get(PlayerPrefs.GetString(LTC.Identity.PlayerIdentityService.ApiBaseUrlPlayerPrefsKey,"https://staging-hello-8shi.encr.app").TrimEnd('/')+"/api/v1/friends/"+path)){
   req.SetRequestHeader("Authorization","Bearer "+token);req.timeout=12;yield return req.SendWebRequest();
   if(!status)yield break;
   if(retry)retry.interactable=true;
   if(req.result!=UnityWebRequest.Result.Success||token!=LTC.Identity.PlayerIdentityService.Current.AccessToken){status.text=fallback+"\n"+(req.responseCode==403&&path.EndsWith("/garden")?"目前無法拜訪，請確認好友關係":"暫時無法取得資料");yield break;}
   status.text="";done(JsonUtility.FromJson<Reply>(req.downloadHandler.text));
  }
 }
 void Board(RectTransform p,int game,int tier,bool recap=false){
  string[] ids={"stroop_color_match","number_order","number_sum","gopher_reaction","card_memory_battle","pipe_connection","supermarket_shopping","true_false_life_quiz"};
  string caption=game==5?"最少步數":game==4?"勝局最少失誤":game==6?"最少錯買":game==7?"最多答對":"最高積分";
  T(p,"V5 本週"+caption,0,0,1,.15f,30);
  var status=T(p,"",0,.16f,1,.48f,29);
  var today=System.DateTime.UtcNow.AddHours(8).Date;
  var records=V5Score.Week(CognitiveAssessmentService.LocalScoreHistory(),ids[game],tier,today);
  bool lower=game>=4 && game<=6;
  status.text=records.Count==0?"本機尚無有效紀錄":"本機前 3 名（"+records.Count+" 場）\n"+
   string.Join("　",records.Take(3).Select(x=>$"第{records.IndexOf(x)+1}名 {x}"));
  var refresh=B(p,"好友週榜",.26f,.74f,.48f,.17f,()=>{});
  string local=status.text;
  refresh.onClick.AddListener(()=>{
   if(!refresh.interactable)return;
   refresh.interactable=false;
   StartCoroutine(Fetch("me/weekly?game="+Codes[game]+"&tier="+tier+"&scoringVersion=5.0.0",r=>{
   if(r==null || r.ScoringVersion!=CognitiveProtocolRegistry.ScoringVersion){status.text=local+"\n好友榜尚未支援 V5";return;}
   if(r.Players!=null)r.Players=(lower?r.Players.OrderBy(x=>x.Score):r.Players.OrderByDescending(x=>x.Score)).ToArray();
   if(r.Players==null||r.Players.Length==0){status.text="本週尚無有效紀錄";return;}
   refresh.gameObject.SetActive(false);int rank=1;
   for(int i=0;i<r.Players.Length;i++){var f=r.Players[i];if(i>0&&f.Score!=r.Players[i-1].Score)rank=i+1;
    if(i>=3&&(!f.Mine||r.Players.Take(3).Any(a=>a.Mine)))continue;
    int k=i>=3?3:i;float step=r.Players.Length>3&&!r.Players.Take(3).Any(a=>a.Mine)?.21f:.263f;
    var line=Box(p,0,.156f+k*step,1,step-.015f,f.Mine?gold:cream);
    if(rank<=3){
     var badge=R(line,"Medal",.035f,.10f,.13f,.80f).gameObject.AddComponent<MeadowMedal>();
     badge.raycastTarget=false;
     badge.rank=rank;
     badge.texture=Resources.Load<Texture2D>("SocialArt/FinishAtlas");
    }
    else T(line,rank.ToString(),0,0,.16f,1,28);
    var face=R(line,"Avatar",.19f,.06f,.18f,.88f).gameObject.AddComponent<Image>();face.sprite=LTCPetCollectionService.GetIdleSprite(string.IsNullOrEmpty(f.Avatar)?"cat":f.Avatar);face.preserveAspect=true;face.enabled=face.sprite!=null;
    T(line,f.Mine?"我":f.Name,.38f,.05f,.34f,.9f,35);T(line,f.Score.ToString(),.72f,0,.25f,1,39);
   }
  },status,local,refresh));
  });
 }
 public static Transform AvatarFrame(Transform row){
  var frame=Box(row,.031f,.126f,.136f,.748f,new Color32(221,236,158,255));frame.name="頭像郵票";
  var fit=frame.gameObject.AddComponent<AspectRatioFitter>();fit.aspectMode=AspectRatioFitter.AspectMode.HeightControlsWidth;fit.aspectRatio=1;
  return frame;
 }
 public static void Back(Transform p,UnityEngine.Events.UnityAction close){
  var b=B(p,"← 返回",.012f,.025f,.167f,.118f,close);b.image.color=new Color32(233,239,163,255);
 }
 public static Transform Ranking(Transform parent){
  var p=R(parent,"InlineWeekly",.268f,.35f,.694f,.567f);var u=p.gameObject.AddComponent<MeadowUI>();
  int index=0,level=1;RectTransform area=null;
  var title=T(p,"",.23f,0,.54f,.178f);
  Button prev=null,next=null;
  prev=B(p,"上一關",.005f,.202f,.19f,.14f,()=>{level=Mathf.Max(1,level-1);Change(0);});
  next=B(p,"下一關",.805f,.202f,.19f,.14f,()=>{level++;Change(0);});
  void Change(int n){index=(index+n+Codes.Length)%Codes.Length;if(n!=0)level=1;prev.gameObject.SetActive(index>=4&&index<=6);next.gameObject.SetActive(index>=4&&index<=6);prev.interactable=level>1;title.text=Names[index]+(index>=4&&index<=6?" 第"+level+"關":"");if(area){area.gameObject.SetActive(false);Destroy(area.gameObject);}area=R(p,"Board",.04f,.20f,.92f,.80f);u.Board(area,index,index>=4&&index<=6?level:0);}
  B(p,"‹",.035f,.01f,.15f,.16f,()=>Change(-1));B(p,"›",.815f,.01f,.15f,.16f,()=>Change(1));Change(0);return p;
 }
 public static Reply VisitData {get;private set;}
 static string[] owners,labels;
 static int visiting;
 public static bool Returning;
 [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
 static void ClearVisit(){VisitData=null;Returning=false;owners=labels=null;}
 public static void MyGarden(){
  ClearVisit();LTC.Mobile.LTCSceneLoader.LoadScene("WillowBank");
 }
 public static void Garden(string[] ids,string[] names,int index){
  if(ids==null||names==null||ids.Length!=names.Length||index<0||index>=ids.Length||GameObject.Find("VisitLoad"))return;
  var ui=Open("VisitLoad");
  foreach(Transform c in ui.transform)c.gameObject.SetActive(false);
  var card=Box(ui.transform,.21f,.34f,.58f,.32f,cream);
  var status=T(card,"正在拜訪好友…",0,.06f,1,.42f,32);
  B(card,"取消",.26f,.51f,.48f,.38f,()=>Destroy(ui.gameObject));
  ui.StartCoroutine(ui.Fetch(UnityWebRequest.EscapeURL(ids[index])+"/garden",data=>{
   if(data==null||data.Pets==null){status.text="花園資料不完整";return;}
   owners=ids;labels=names;visiting=index;VisitData=data;
   LTC.Mobile.LTCSceneLoader.LoadScene("WillowBank");
  },status));
 }
 public static void VisitControls(Transform canvas){
  foreach(Transform child in canvas)child.gameObject.SetActive(false);
  string title=string.IsNullOrWhiteSpace(labels[visiting])?owners[visiting]:labels[visiting].Replace("\n"," ").Replace("\r"," ");
  var chars=new System.Globalization.StringInfo(title);
  if(chars.LengthInTextElements>9)title=chars.SubstringByTextElements(0,8)+"…";
  var card=Box(canvas,.25f,.025f,.50f,.11f,cream);
  T(card,title+"的花園",.03f,0,.94f,1,38).supportRichText=false;
  B(canvas,"‹ 返回好友",.025f,.025f,.21f,.11f,()=>{
   ClearVisit();Returning=true;LTC.Mobile.LTCSceneLoader.LoadScene("GameScene");
  });
  if(owners.Length>1)B(canvas,"下一位好友 ›",.715f,.85f,.26f,.12f,()=>Garden(owners,labels,(visiting+1)%owners.Length),true);
  if(VisitData.Pets.Length==0)T(Box(canvas,.29f,.15f,.42f,.09f,cream),"好友還沒有寵物",0,0,1,1,28);
 }
}
