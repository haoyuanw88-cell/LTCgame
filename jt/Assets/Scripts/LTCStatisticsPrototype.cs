using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using LTCCognitiveAssessment;

/// <summary>Baked, editable uGUI prototype. No sample scores or cohort data are invented.</summary>
public class LTCStatisticsPrototype : MonoBehaviour
{
    public Sprite background;
    public Sprite panelSkin;
    public Sprite tabSkin;
    public Sprite[] gameIcons;
    public Sprite[] navigationIcons;
    [SerializeField] Button[] navigationButtons;
    [SerializeField] TMP_Text[] gameCounts;
    [SerializeField] TMP_Text[] summaryValues;
    CanvasGroup oldNavigation;
    float savedAlpha;
    bool savedInteractable,savedRaycasts;
    int selectedGame=0;
    Coroutine cloudRoutine;
    LTCStatisticsCloud.Response cloud;
    string cloudError;
    LTC.Identity.IPlayerIdentityProvider identity;
    static readonly string[] GameIds={"stroop_color_match","number_order","number_sum","card_memory_battle","pipe_connection","supermarket_shopping","true_false_life_quiz","gopher_reaction"};
    [SerializeField] TMP_FontAsset font;
    [SerializeField] GameObject[] pages;
    [SerializeField] Button[] tabs;
    [SerializeField] TMP_Text trendStatus;
    [SerializeField] TMP_Text rangeCaption;
    [SerializeField] TMP_Text summary;
    [SerializeField] CognitiveTrendChartGraphic chart;
    [SerializeField] TMP_Text detail;
    [SerializeField] int selectedTab;
    // Existing players may not have played during the latest 30 days.  Start
    // with the widest supported window so their valid history is visible as
    // soon as the statistics page opens; they can still switch to 7/30 days.
    int days = 90;
    RectTransform navigation;
    Vector2 navMin,navMax,navOffsetMin,navOffsetMax;
    Image[] navImages;
    Color[] navColors;
    TMP_Text[] navTexts;
    Color[] navTextColors;
    GameObject idCanvas;
    bool idWasActive;
    readonly Color ink = new Color(.25f,.19f,.15f);
    readonly Color cream = new Color(1f,.975f,.91f);
    readonly Color teal = new Color(.44f,.70f,.65f);
    readonly Color[] colors = {new Color(.97f,.77f,.64f),new Color(.69f,.83f,.91f),new Color(.92f,.73f,.77f)};
    static readonly string[] Titles = {"顏色文字判斷","數字由小到大","數字加總","翻牌記憶","旋轉接水管","超市購物","生活常識判斷","地鼠反應"};
    static readonly string[] Descriptions = {"注意力與抑制控制","處理速度與視覺搜尋","執行功能與數字操作","視覺記憶","視覺空間規劃","購物清單與記憶","生活知識與判斷","反應與動作協調"};

    public void Build(TMP_FontAsset suppliedFont)
    {
        font = suppliedFont;
        var old = transform.Find("StatisticsPrototype");
        if (old) DestroyImmediate(old.gameObject);
        // Keep previous UI as a reversible layout backup; the controller can still bind its references.
        foreach (Transform child in transform) child.gameObject.SetActive(false);
        var baseImage=GetComponent<Image>();if(baseImage){baseImage.sprite=null;baseImage.color=new Color(.84f,.76f,.63f);}
        var root = Panel(transform,"StatisticsPrototype",Color.white,0,0,1,1);
        var fit=root.gameObject.AddComponent<AspectRatioFitter>();fit.aspectMode=AspectRatioFitter.AspectMode.FitInParent;fit.aspectRatio=16f/9f;
        root.GetComponent<Image>().sprite=background;root.GetComponent<Image>().type=Image.Type.Simple;
        var topNote=Label(root,"TopNote","與遊戲相伴\n天天都有好心情",24,.035f,.905f,.18f,.98f);
        topNote.alignment=TextAlignmentOptions.Center;
        topNote.enableAutoSizing=false;topNote.fontSize=24;
        topNote.fontSizeMin=24;
        topNote.fontSizeMax=24;
        Label(root,"TopRight","遊戲讓生活\n更豐富",20,.78f,.91f,.90f,.985f);
        tabs=new Button[3]; pages=new GameObject[3];
        string[] names={"個人趨勢","同齡參考","各遊戲表現"};
        for(int i=0;i<3;i++)
        {
            float x=.215f+i*.169f;
            tabs[i]=ButtonAt(root,"Tab"+i,names[i],x,.883f,x+.166f,.984f,Color.white);
            tabs[i].image.sprite=tabSkin;
            pages[i]=Panel(root,"Page"+i,Color.clear,.05f,.17f,.95f,.88f).gameObject;
        }
        BuildTrend(pages[0].transform);
        BuildCohort(pages[1].transform);
        BuildGames(pages[2].transform);
        Label(root,"FooterNote","遊戲表現僅供參考，不代表醫療診斷",30,.15f,.112f,.79f,.177f);
        ButtonAt(root,"RefreshCloud","重新整理",.80f,.115f,.95f,.18f,Color.white);
        var nav=Panel(root,"Navigation",Color.white,.035f,.006f,.965f,.101f);
        navigationButtons=new Button[5];var navNames=new[]{"遊戲","統計","商店","寵物","我的"};
        for(int i=0;i<5;i++){
            var b=ButtonAt(nav,"Nav"+i,"",i*.2f+.003f,.04f,(i+1)*.2f-.003f,.96f,i==1?colors[2]:Color.white);navigationButtons[i]=b;
            AddIcon(b.transform,"Icon",navigationIcons[i],.10f,.10f,.36f,.90f);
            Label(b.transform,"Name",navNames[i],28,.4f,.08f,.94f,.92f,true);
        }
        Bind(); SelectTab(2);
    }

    void BuildTrend(Transform p)
    {
        Label(p,"Title","我的遊玩趨勢",38,.035f,.86f,.80f,.98f,true);
        summaryValues=new TMP_Text[3];
        var summaryNames=new[]{"遊玩紀錄","完成遊戲","近七天參與"};
        for(int i=0;i<3;i++){var c=Panel(p,"SummaryCard"+i,colors[i],.01f+i*.335f,.61f,.33f+i*.335f,.845f);AddIcon(c,"Icon",navigationIcons[i==1?0:1],.045f,.15f,.24f,.85f);Label(c,"Name",summaryNames[i],24,.30f,.57f,.94f,.91f,true);summaryValues[i]=Label(c,"Value","—",34,.30f,.08f,.94f,.58f,true);}
        summary=Label(p,"Summary","全部遊戲",20,.035f,.495f,.26f,.60f);
        ButtonAt(p,"NextGame","切換遊戲",.26f,.51f,.43f,.60f,colors[1]);
        for(int i=0;i<3;i++) ButtonAt(p,"Range"+i,new[]{"7 天","30 天","90 天"}[i],.51f+i*.16f,.51f,.66f+i*.16f,.60f,Color.white);
        var graph=Panel(p,"Graph",Color.white,.095f,.15f,.96f,.475f);
        DestroyImmediate(graph.GetComponent<Image>());
        chart=graph.gameObject.AddComponent<CognitiveTrendChartGraphic>();
        chart.raycastTarget=false;
        for (int i = 0; i <= 4; i++)
        {
            float fraction = i / 4f;
            RectTransform label = Label(graph, "Y" + i, (i * 25).ToString(), 17, 0, fraction, 0, fraction).rectTransform;
            float offset = Mathf.Lerp(CognitiveTrendChartGraphic.PlotInset, -CognitiveTrendChartGraphic.PlotInset, fraction);
            label.offsetMin = new Vector2(-110f, offset - 24f);
            label.offsetMax = new Vector2(-12f, offset + 24f);
        }
        rangeCaption=Label(p,"Dates","29 天前",17,.10f,.085f,.50f,.14f);
        var today=Label(p,"Today","今天",17,.80f,.085f,.96f,.14f);today.alignment=TextAlignmentOptions.MidlineRight;
        trendStatus=Label(p,"Status","尚無有效紀錄",30,.1f,0,.95f,.085f);
    }
    void BuildCohort(Transform p)
    {
        Label(p,"Title","和同齡玩家比一比",38,.035f,.86f,.8f,.98f,true);
        Label(p,"Explanation","選擇遊戲以查看同齡參考",21,.035f,.75f,.68f,.85f);
        ButtonAt(p,"NextGame","切換遊戲",.76f,.76f,.97f,.85f,colors[1]);
        Panel(p,"DistributionPlaceholder",new Color(.85f,.93f,1f),.015f,.1f,.64f,.73f);
        Label(p,"EmptyTitle","同齡參考資料尚未提供",25,.05f,.44f,.60f,.56f,true);
        Label(p,"EmptyBody","資料充足後，這裡將顯示分布圖與你的位置。",20,.05f,.28f,.60f,.43f);
        string[] labels={"你的分數\n—","同齡中位數\n—","參考玩家\n資料待接入"};
        for(int i=0;i<3;i++)
        {
            var card=Panel(p,"Metric"+i,colors[i],.66f,.53f-i*.215f,.99f,.73f-i*.215f);
            AddIcon(card,"Icon",navigationIcons[i==0?1:4],.04f,.15f,.24f,.85f);
            Label(card,"Value",labels[i],25,.29f,.1f,.94f,.9f,true);
        }
        Label(p,"Notice","平台遊戲表現參考；尚未校正難度，不代表醫療診斷。",18,.035f,.015f,.965f,.09f);
    }
    void BuildGames(Transform p)
    {
        Label(p,"Title","每款遊戲的足跡",38,.03f,.86f,.9f,.98f,true);
        var viewport=Panel(p,"GamesScroll",Color.clear,.025f,.12f,.975f,.84f);
        viewport.gameObject.AddComponent<RectMask2D>();
        var content=Panel(viewport,"Content",Color.clear,0,1,1,1);
        content.pivot=new Vector2(.5f,1);
        content.sizeDelta=new Vector2(0,1160);
        var scroll=viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport=viewport;scroll.content=content;scroll.horizontal=false;scroll.vertical=true;
        scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=45;
        gameCounts=new TMP_Text[8];
        for(int i=0;i<8;i++)
        {
            int col=i%2,row=i/2;
            float x=.005f+col*.50f,y=1f-(row+1)*.25f+.008f;
            var palette=new[]{new Color(1f,.88f,.89f),new Color(.91f,.96f,.80f),new Color(1f,.95f,.79f),new Color(1f,.88f,.89f),new Color(.83f,.91f,1f),new Color(1f,.95f,.79f),new Color(1f,.88f,.89f),new Color(.91f,.96f,.80f)};
            var card=Panel(content,"Game"+i,palette[i],x,y,x+.48f,y+.234f);
            var title=Label(card,"Title",Titles[i],36,.055f,.76f,.945f,.96f,true);title.alignment=TextAlignmentOptions.Center;
            AddIcon(card,"Icon",gameIcons[i],.045f,.28f,.30f,.75f);
            gameCounts[i]=Label(card,"Count","—",34,.33f,.49f,.96f,.72f,true);
            Label(card,"Description",Descriptions[i],30,.33f,.28f,.96f,.49f);
            ButtonAt(card,"Inspect"+i,"查看紀錄  ›",.14f,.055f,.86f,.27f,palette[i]);
        }
        detail=Label(p,"Detail","點選遊戲，查看自己的歷次表現。",18,.15f,.015f,.92f,.10f);
    }
    void OnEnable()
    {
        if(pages==null || pages.Length!=3 || !pages[2]) return;
        Bind(); SelectTab(selectedTab);
        if(Application.isPlaying) InstallRadar();
        if(Application.isPlaying){identity=LTC.Identity.PlayerIdentityService.Current;identity.IdentityChanged+=IdentityChanged;RequestCloud();}
        var oldNav=transform.parent.Find("底部導覽");
        if(oldNav){oldNavigation=oldNav.GetComponent<CanvasGroup>();if(!oldNavigation)oldNavigation=oldNav.gameObject.AddComponent<CanvasGroup>();savedAlpha=oldNavigation.alpha;savedInteractable=oldNavigation.interactable;savedRaycasts=oldNavigation.blocksRaycasts;oldNavigation.alpha=0;oldNavigation.interactable=false;oldNavigation.blocksRaycasts=false;}
        navigation=transform.parent.Find("底部導覽") as RectTransform;
        if(navigation)
        {
            navMin=navigation.anchorMin;navMax=navigation.anchorMax;navOffsetMin=navigation.offsetMin;navOffsetMax=navigation.offsetMax;
            navImages=navigation.GetComponentsInChildren<Image>(true);navColors=navImages.Select(i=>i.color).ToArray();
            navTexts=navigation.GetComponentsInChildren<TMP_Text>(true);navTextColors=navTexts.Select(t=>t.color).ToArray();
            Rect(navigation,.025f,.012f,.975f,.105f);
            foreach(var image in navImages) image.color=image.name=="統計"?teal:cream;
            foreach(var text in navTexts) text.color=ink;
        }
        var canvas=UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include).FirstOrDefault(c=>c.name=="LTC Player ID Canvas");
        if(canvas){idCanvas=canvas.gameObject;idWasActive=idCanvas.activeSelf;idCanvas.SetActive(idWasActive);}
    }
    void InstallRadar()
    {
        var root=transform.Find("StatisticsPrototype");
        if(!root || root.Find("RadarButton")) return;
        root.Find("TopRight")?.gameObject.SetActive(false);
        ButtonAt(root,"RadarButton","表現雷達圖",.745f,.883f,.95f,.984f,new Color32(202,224,169,255))
            .onClick.AddListener(OpenRadar);
    }

    void OpenRadar()
    {
        if(history) return;
        var player=CognitiveAssessmentService.CurrentUserId;
        var axes=new[]{CognitiveDomain.AttentionInhibitoryControl,CognitiveDomain.ProcessingSpeedVisualSearch,
            CognitiveDomain.ExecutiveFunctionNumericalReasoning,CognitiveDomain.WorkingMemory,
            CognitiveDomain.VisuospatialAbility,CognitiveDomain.Language};
        var names=new[]{"注意與抑制","速度與搜尋","執行與數理","工作記憶","視覺空間","語言判斷"};

        history=Panel(transform.Find("StatisticsPrototype"),"Radar",new Color(0,0,0,.35f),0,0,1,1);
        history.GetComponent<Image>().sprite=null;
        var paper=Panel(history,"Paper",cream,.02f,.025f,.98f,.975f);
        ButtonAt(paper,"Back","‹ 返回",.025f,.86f,.17f,.97f,colors[0])
            .onClick.AddListener(()=>Destroy(paper.parent.gameObject));
        TMP_Text Center(Transform parent,string key,string value,float size,float x,float y,float w,float h)
        {
            var label=Label(parent,key,value,size,x-w/2,y-h/2,x+w/2,y+h/2,true);
            label.alignment=TextAlignmentOptions.Center;
            label.fontSizeMin=18;
            label.enableAutoSizing=true;
            return label;
        }
        Center(paper,"Title","我的表現雷達圖",46,.5f,.915f,.55f,.10f);
        var graph=new GameObject("Chart",typeof(RectTransform),typeof(CanvasRenderer));
        graph.transform.SetParent(paper,false);
        Rect((RectTransform)graph.transform,.09f,.215f,.41f,.784f);
        var radar=graph.AddComponent<LTCRadarGraphic>();
        radar.raycastTarget=false;
        var chips=new Image[axes.Length];
        var labels=new TMP_Text[axes.Length];
        for(int i=0;i<axes.Length;i++)
        {
            Vector2 dir=LTCRadarGraphic.Direction(i);
            float x=.255f+dir.x*.183f,y=.50f+dir.y*(i%3==0 ? .342f : .38f);
            Center(paper,"Axis"+i,names[i],31,x,y+.031f,.15f,.06f);
            var chip=Panel(paper,"Score"+i,Color.white,
                x-.071f,y-.057f,x+.071f,y+.006f);
            chips[i]=chip.GetComponent<Image>();
            labels[i]=Center(chip,"Value","",28,.5f,.5f,.94f,.94f);
        }
        var card=Panel(paper,"Summary",new Color(1f,.91f,.76f),.515f,.51f,.955f,.805f);
        Center(card,"Heading","近期表現紀錄",36,.5f,.79f,.94f,.25f);
        var total=Center(card,"Total","",62,.5f,.48f,.94f,.35f);
        var coverage=Center(card,"Coverage","",30,.5f,.17f,.96f,.24f);
        Center(paper,"Scope","金色標記表示你的分數\n中心 0 分，每圈 25 分，外框 100 分",31,.735f,.41f,.45f,.16f);
        var hint=Center(paper,"Hint","",29,.735f,.22f,.45f,.15f);
        Center(paper,"Note","遊戲表現不代表醫療診斷",28,.50f,.06f,.75f,.07f);
        void Display(CognitiveDomainScore[] data,string source)
        {
            radar.SetValues(data.Select(s=>s==null ? float.NaN : s.score/100f).ToArray());
            for(int i=0;i<data.Length;i++)
            {
                var s=data[i];
                chips[i].color=s==null ? new Color(.91f,.87f,.79f) : new Color(.83f,.91f,.72f);
                labels[i].text=s==null ? "—" : $"{s.score:0.#} 分 · {s.contributingSessions} 場";
            }
            int count=data.Count(s=>s!=null);
            total.text=$"{count} / 6 項";
            coverage.text="每項至少 3 場，分開比較";
            hint.text=source+"\n同款同關最近 3–5 場中位數";
        }
        var retry=ButtonAt(paper,"Reload","重新整理",.82f,.86f,.975f,.97f,colors[0]);
        void Reload()
        {
            var latest=CognitiveScoring.BuildProfile(player,CognitiveAssessmentService.GetStatisticsHistory());
            Display(axes.Select(axis=>latest.domains.Find(d=>d.domain==axis)).ToArray(),"V5 本機紀錄");
        }
        retry.onClick.AddListener(Reload);
        retry.GetComponentInChildren<TMP_Text>().text="本機";
        var server=ButtonAt(paper,"Server","雲端",.69f,.86f,.81f,.97f,colors[0]);
        server.onClick.AddListener(()=>{
            server.interactable=retry.interactable=false;
            StartCoroutine(LTCStatisticsCloud.FetchRadar(GameIds,()=>paper && paper.parent==history,(remote,error)=>{
                if(!paper || paper.parent!=history)return;
                server.interactable=retry.interactable=true;
                if(remote==null || remote.domains.Count==0){Reload();hint.text="保留本機紀錄｜"+(error??"雲端尚無可比較的 V5 紀錄");return;}
                Display(axes.Select(axis=>remote.domains.Find(d=>d.domain==axis)).ToArray(),"V5 雲端紀錄");
            }));
        });
        Reload();
    }

    void OnDisable()
    {
        if(history)Destroy(history.gameObject);
        if(identity!=null){identity.IdentityChanged-=IdentityChanged;identity=null;}
        if(cloudRoutine!=null){StopCoroutine(cloudRoutine);cloudRoutine=null;}
        cloud=null;
        if(oldNavigation){oldNavigation.alpha=savedAlpha;oldNavigation.interactable=savedInteractable;oldNavigation.blocksRaycasts=savedRaycasts;oldNavigation=null;}
        if(!navigation || navColors==null) return;
        navigation.anchorMin=navMin;navigation.anchorMax=navMax;navigation.offsetMin=navOffsetMin;navigation.offsetMax=navOffsetMax;
        for(int i=0;i<navImages.Length;i++) if(navImages[i])navImages[i].color=navColors[i];
        for(int i=0;i<navTexts.Length;i++) if(navTexts[i])navTexts[i].color=navTextColors[i];
        if(idCanvas)idCanvas.SetActive(idWasActive);
        navColors=null;
    }
    void Bind()
    {
        if(tabs==null || pages==null) return;
        for(int i=0;i<tabs.Length;i++)
        {
            int n=i;
            tabs[i].onClick.RemoveAllListeners(); tabs[i].onClick.AddListener(()=>SelectTab(n));
        }
        for(int i=0;i<3;i++)
        {
            int n=new[]{7,30,90}[i];
            var b=pages[0].transform.Find("Range"+i).GetComponent<Button>();
            b.onClick.RemoveAllListeners(); b.onClick.AddListener(()=>{days=n;RequestCloud();});
        }
        for(int i=0;i<8;i++)
        {
            int n=i; var b=pages[2].transform.Find("GamesScroll/Content/Game"+i+"/Inspect"+i).GetComponent<Button>();
            b.onClick=new Button.ButtonClickedEvent(); b.onClick.AddListener(()=>OpenHistory(n));
        }
        for(int page=0;page<2;page++){int pg=page;var next=pages[page].transform.Find("NextGame")?.GetComponent<Button>();if(next){next.onClick.RemoveAllListeners();next.onClick.AddListener(()=>{selectedGame++;if(selectedGame>=8)selectedGame=0;RequestCloud();});}}
        var refresh=transform.Find("StatisticsPrototype/RefreshCloud")?.GetComponent<Button>();if(refresh){refresh.onClick.RemoveAllListeners();refresh.onClick.AddListener(()=>{var service=identity as LTC.Identity.PlayerIdentityService;if(service!=null&&service.RequiresGoogleSignIn)LTC.Mobile.LTCSceneLoader.LoadScene("LoginScene");else RequestCloud();});}
        if(navigationButtons!=null){var names=new[]{"遊戲","統計","商店","寵物","我的"};for(int i=0;i<navigationButtons.Length;i++){string n=names[i];navigationButtons[i].onClick.RemoveAllListeners();navigationButtons[i].onClick.AddListener(()=>{var original=transform.parent.Find("底部導覽/"+n)?.GetComponent<Button>();if(original)original.onClick.Invoke();});}}
    }
    public void SelectTab(int index)
    {
        selectedTab=Mathf.Clamp(index,0,2);
        for(int i=0;i<3;i++) {pages[i].SetActive(i==selectedTab); tabs[i].image.color=i==selectedTab?colors[2]:Color.white;}
        if(selectedTab==2){Canvas.ForceUpdateCanvases();var sc=pages[2].GetComponentInChildren<ScrollRect>(true);if(sc)sc.verticalNormalizedPosition=1;}
        if(Application.isPlaying){RenderCloud();return;}
        // Editor previews must never initialize a login service or read another
        // account's local history. Live values are supplied only by the API.
        if(selectedTab==0){chart.SetValues(Enumerable.Repeat(float.NaN,days).ToArray(),colors[2]);trendStatus.text="執行遊戲並登入後載入雲端統計";}
        if(selectedTab==2&&gameCounts!=null)foreach(var label in gameCounts)label.text="—";
    }
    void IdentityChanged(){if(history)Destroy(history.gameObject);cloud=null;RequestCloud();}
    void RequestCloud()
    {
        if(!Application.isPlaying)return;
        if(cloudRoutine!=null)StopCoroutine(cloudRoutine);
        cloud=null;cloudError="雲端資料讀取中…";RenderCloud();
        cloudRoutine=StartCoroutine(LTCStatisticsCloud.Fetch(days,selectedGame,(data,error)=>{cloud=data;cloudError=error;RenderCloud();}));
    }
    void RenderCloud()
    {
        if(pages==null||pages.Length<3)return;
        var historyCaption=pages[0].transform.Find("SummaryCard0/Name")?.GetComponent<TMP_Text>();
        if(historyCaption)historyCaption.text="遊玩紀錄";
        var refreshLabel=transform.Find("StatisticsPrototype/RefreshCloud/Label")?.GetComponent<TMP_Text>();if(refreshLabel){var service=identity as LTC.Identity.PlayerIdentityService;refreshLabel.text=service!=null&&service.RequiresGoogleSignIn?"Google 登入":"重新整理";}
        RefreshTrend();
        if(cloud?.scoringVersion=="5.0.0" && cloud.completed>0 && cloud.gameCode==LTCStatisticsCloud.Codes[selectedGame]){
            var daily=Enumerable.Repeat(float.NaN,days).ToArray();
            var first=DateTime.UtcNow.AddHours(8).Date.AddDays(1-days);
            if(DateTime.TryParseExact(cloud.startDate,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out var start))first=start;
            foreach(var point in cloud.trend){
                if(!DateTime.TryParseExact(point.date,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out var date))continue;
                int index=(date-first).Days;
                if(index>=0 && index<days && point.score>=0 && point.score<=100)daily[index]=point.score;
            }
            chart.SetValues(daily,new Color(.81f,.37f,.43f));
            summaryValues[0].text=daily.Count(x=>!float.IsNaN(x))+" 天";
            summaryValues[1].text=cloud.completed+" 場";
            summaryValues[2].text=cloud.activeDays7+" 天";
            string level=cloud.level>0?$"第 {cloud.level} 關　":"";
            trendStatus.text="V5 雲端｜"+level+"每日中位數（台北）　"+cloud.change;
        }
        var records=CognitiveAssessmentService.GetStatisticsHistory();
        for(int i=0;i<8;i++)
        {
            int n=records.Count(s=>s.gameId==GameIds[i] && CognitiveScoring.IsCurrentTrendEligible(s));
            if(cloud!=null)n=cloud.games.FirstOrDefault(x=>x.gameCode==LTCStatisticsCloud.Codes[i])?.completed??0;
            gameCounts[i].text=n==0?"查看紀錄":$"V5 有效 {n} 場";
        }
        detail.text=cloud==null?"本機最近 500 筆｜點選遊戲查看各版本歷程":"雲端 V5 有效場次｜點入後可切換本機與雲端歷程";
        RenderCohort();
    }
    void RenderCohort()
    {
        var p=pages[1].transform;var c=cloud?.cohort;
        if(cloud?.scoringVersion!=CognitiveProtocolRegistry.ScoringVersion) c=null;
        p.Find("Explanation").GetComponent<TMP_Text>().text=(selectedGame<0?"請先切換至一款遊戲":Titles[selectedGame])+" · 最近 "+days+" 天";
        string title="尚無 V5 同齡參考",body="未納入舊版或版本不明的統計。";
        bool show=c!=null&&(c.status=="ready"||c.status=="small_sample");
        if(c!=null){switch(c.status){case "select_game":title="請選擇一款遊戲";body="同齡參考不混合不同遊戲的分數。";break;case "missing_age":title="請先在「我的」填寫出生日期";body="年齡資料完整後，才能選取同齡段。";break;case "no_peers":title="目前沒有符合條件的其他玩家";body="使用同遊戲、同齡段、所選期間內的有效評分。";break;default:title=c.ageMin+"–"+c.ageMax+" 歲 · "+c.players+" 位參考玩家";body=c.status=="small_sample"?"樣本較少，僅供參考；不顯示百分位排名。":c.hasScore?"你的表現位於第 "+c.percentile.ToString("0")+" 百分位（非臨床常模）":"你尚無有效評分，先顯示同齡分布。";break;}}
        var t=p.Find("EmptyTitle").GetComponent<TMP_Text>();t.text=title;Rect(t.rectTransform,.045f,show?.62f:.44f,.615f,show?.73f:.61f);t.fontSizeMax=32;
        var b=p.Find("EmptyBody").GetComponent<TMP_Text>();b.text=body;Rect(b.rectTransform,.045f,show?.49f:.24f,.615f,show?.62f:.43f);b.fontSizeMax=30;
        string[] texts={"你的分數\n"+(c!=null&&c.hasScore?c.score.ToString("0.0"):"—"),"同齡中位數\n"+(show?c.median.ToString("0.0"):"—"),"參考玩家\n"+(c==null?"—":c.players+" 人")};
        for(int i=0;i<3;i++)p.Find("Metric"+i+"/Value").GetComponent<TMP_Text>().text=texts[i];
        var existing=p.Find("DistributionBars");if(existing)existing.gameObject.SetActive(show);
        if(!show)return;
        if(!existing){var holder=Panel(p,"DistributionBars",Color.clear,.045f,.17f,.615f,.48f);existing=holder;for(int i=0;i<5;i++){Panel(holder,"Bar"+i,teal,.04f+i*.19f,.16f,.17f+i*.19f,.8f);Label(holder,"N"+i,"",17,.02f+i*.19f,.81f,.19f+i*.19f,1);Label(holder,"X"+i,new[]{"0–19","20–39","40–59","60–79","80–100"}[i],15,.02f+i*.19f,0,.19f+i*.19f,.15f);}}
        int max=c.bins==null||c.bins.Length!=5?1:Math.Max(1,c.bins.Max());
        for(int i=0;i<5;i++){int n=c.bins!=null&&c.bins.Length==5?c.bins[i]:0;Rect((RectTransform)existing.Find("Bar"+i),.04f+i*.19f,.16f,.17f+i*.19f,.16f+.63f*n/max);existing.Find("N"+i).GetComponent<TMP_Text>().text=n+" 人";}
    }
    [Serializable] class HistoryRow {public string Date,ScoringVersion; public int RewardCoins;public int Duration;public float Score;public bool Valid;}
    [Serializable] class HistoryPage {public HistoryRow[] Rows;public bool More;}
    RectTransform history;
    static Sprite whiteHistoryPaper;
    void OpenHistory(int game){
        if(history)Destroy(history.gameObject);
        // Use a top-level detail surface so the list viewport cannot clip it and the
        // statistics tabs cannot receive pointer input behind the detail screen.
        var root=transform.Find("StatisticsPrototype");
        history=Panel(root,"單款遊戲歷次紀錄",Color.clear,0,0,1,1);
        // Transparent input shield retains modal behaviour in the visible margin.
        var view=Panel(history,"圓角紙面",Color.white,.017f,.024f,.983f,.976f);
        if(!whiteHistoryPaper){var tex=Resources.Load<Texture2D>("HistoryArt/WhitePaper");if(tex)whiteHistoryPaper=Sprite.Create(tex,new Rect(0,0,tex.width,tex.height),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect,new Vector4(32,32,32,32));}
        if(whiteHistoryPaper){var paper=view.GetComponent<Image>();paper.sprite=whiteHistoryPaper;paper.type=Image.Type.Sliced;paper.pixelsPerUnitMultiplier=1;}
        view.SetAsLastSibling();view.GetComponent<Image>().raycastTarget=true;
        var scroll=pages[2].GetComponentInChildren<ScrollRect>();if(scroll)scroll.StopMovement();
        RawImage Art(string key,float x,float y,float xx,float yy){
            var g=new GameObject(key,typeof(RectTransform),typeof(RawImage));g.transform.SetParent(view,false);
            Rect((RectTransform)g.transform,x,y,xx,yy);var img=g.GetComponent<RawImage>();img.texture=Resources.Load<Texture2D>("HistoryArt/"+key);img.raycastTarget=false;return img;}
        Art("TitleClear",.23f,.80f,.78f,.98f);
        var exit=ButtonAt(view,"Back","‹ 返回",.018f,.845f,.168f,.96f,new Color32(228,235,191,255));
        exit.onClick.AddListener(()=>Destroy(view.parent.gameObject));
        var bunny=LTCPetCollectionService.GetIdleSprite("rabbit");
        if(bunny)AddIcon(view,"寵物兔子",bunny,.013f,.035f,.135f,.33f);
        var info=Label(view,"Status","",30,.12f,.70f,.95f,.80f,true);info.alignment=TextAlignmentOptions.Center;
        var headings=Panel(view,"表頭",new Color32(217,233,178,255),.14f,.57f,.96f,.69f);
        for(int j=0;j<3;j++)Label(headings,"欄名"+j,new[]{"遊玩日期","遊玩時間","版本與表現"}[j],37,j/3f,0,(j+1)/3f,1,true).alignment=TextAlignmentOptions.Center;
        ButtonAt(view,"SessionDetails","本機詳情",.14f,.01f,.42f,.14f,new Color32(217,233,178,255)).onClick.AddListener(()=>LocalSessions(view,game));
        var lines=new TMP_Text[4,3];var bands=new RectTransform[4];
        for(int i=0;i<4;i++){var band=bands[i]=Panel(view,"紀錄列"+i,i%2==0?new Color32(253,239,208,255):new Color32(233,236,195,255),.14f,.46f-i*.108f,.96f,.56f-i*.108f);
            for(int j=0;j<3;j++){var t=lines[i,j]=Label(band,"值"+j,"",33,j/3f,0,(j+1)/3f,1,true);t.alignment=TextAlignmentOptions.Center;}}
        int page=0;var prev=ButtonAt(view,"Prev","上一頁",.45f,.01f,.69f,.14f,Color.white);var next=ButtonAt(view,"Next","下一頁",.71f,.01f,.95f,.14f,Color.white);
        var local=CognitiveAssessmentService.GetStatisticsHistory().Where(x=>x.gameId==GameIds[game] && x.result!=null).ToList();
        bool remote=cloud!=null;int generation=0;
        var toggle=ButtonAt(view,"CloudArchive",remote?"本機紀錄":"雲端紀錄",.78f,.845f,.97f,.96f,Color.white);
        toggle.onClick.AddListener(()=>{
            remote=!remote;page=0;generation++;toggle.GetComponentInChildren<TMP_Text>().text=remote?"本機紀錄":"雲端紀錄";Load();
        });
        void Load(){
            prev.interactable=next.interactable=false;
            foreach(var band in bands)band.gameObject.SetActive(false);
            if(remote){info.text=Titles[game]+"｜正在讀取雲端摘要…";StartCoroutine(ReadHistory());return;}
            info.text=Titles[game]+$"｜本機 {local.Count} 場";
            int i=0;
            foreach(var x in local.Skip(page*4).Take(4)){
                bands[i].gameObject.SetActive(true);
                lines[i,0].text=V5Score.Day(x.endedAtUnixMs).ToString("yyyy/MM/dd");
                lines[i,1].text=((x.endedAtUnixMs-x.startedAtUnixMs)/1000)+" 秒";
                lines[i,2].text=x.result.scoringVersion=="5.0.0"?x.result.ScoreLabel:$"舊版 {x.result.performanceScore:0.#} 分";
                i++;
            }
            prev.interactable=page>0;next.interactable=(page+1)*4<local.Count;
        }
        System.Collections.IEnumerator ReadHistory(){int request=generation;var account=LTC.Identity.PlayerIdentityService.Current;if(!account.IsReady){info.text="請先登入以查看自己的紀錄";yield break;}
            var token=account.AccessToken;string url=PlayerPrefs.GetString(LTC.Identity.PlayerIdentityService.ApiBaseUrlPlayerPrefsKey,"https://staging-hello-8shi.encr.app").TrimEnd('/')+"/api/v1/player/game-history?game="+GameIds[game]+"&scoringVersion=all&page="+page;
            using(var req=UnityEngine.Networking.UnityWebRequest.Get(url)){req.timeout=15;req.SetRequestHeader("Authorization","Bearer "+token);yield return req.SendWebRequest();
                if(!view||request!=generation)yield break;if(!account.IsReady||account.AccessToken!=token){Destroy(view.parent.gameObject);yield break;}
                if(req.result!=UnityEngine.Networking.UnityWebRequest.Result.Success){info.text="紀錄未能載入，請返回後重試";yield break;}
                HistoryPage data;
                try { data=Newtonsoft.Json.JsonConvert.DeserializeObject<HistoryPage>(req.downloadHandler.text); }
                catch(Newtonsoft.Json.JsonException){data=null;}
                if(data?.Rows==null){info.text="紀錄格式不符，請返回後重試";yield break;}
                var rows=data.Rows.Where(r=>r!=null&&!string.IsNullOrEmpty(r.Date)).Take(4).ToArray();
                info.text=Titles[game]+" 雲端｜"+(rows.Length==0?"尚無紀錄":"第 "+(page+1)+" 頁");
                for(int i=0;i<rows.Length;i++){
                    bands[i].gameObject.SetActive(true);var r=rows[i];
                    lines[i,0].text=r.Date.Replace("-","/");
                    lines[i,1].text=Mathf.RoundToInt(r.Duration/1000f)+" 秒";
                    var score=r.Valid && r.Score>=0 && r.Score<=100?r.Score.ToString("0.#")+" 分":"—";
                    lines[i,2].text=(r.ScoringVersion=="5.0.0"?"V5 ":"舊版 ")+score+$"　+{r.RewardCoins} 幣";
                }
                prev.interactable=page>0;next.interactable=data.More;}}
        prev.onClick.AddListener(()=>{page--;Load();});next.onClick.AddListener(()=>{page++;Load();});Load();
    }
    // Never match cloud dates to local sessions: multiple plays can share a date and score.
    void LocalSessions(RectTransform view,int game){
        if(view.Find("本機詳情"))return;
        var key=LTC.Identity.PlayerIdentityService.Current.StableLocalPlayerKey;
        var sessions=CognitiveAssessmentService.GetStatisticsHistory()
            .Where(s=>s.anonymousUserId==key && s.gameId==GameIds[game] && s.result!=null &&
                CognitiveScoring.IsCurrentTrendEligible(s) && s.result.validResponseCount>0 &&
                s.result.performanceScore>=0 && s.result.performanceScore<=100)
            .ToArray();
        var card=Panel(view,"本機詳情",new Color32(255,249,234,255),.012f,.012f,.988f,.988f);
        card.GetComponent<Image>().raycastTarget=true;
        TMP_Text Line(string name,float y,float height,float size){
            var text=Label(card,name,"",size,.04f,y,.96f,y+height,true);
            text.alignment=TextAlignmentOptions.Center;
            text.richText=false;
            return text;
        }
        var title=Line("遊戲",.855f,.12f,42);
        title.text=Titles[game]+"｜本機詳情";
        var date=Line("時間",.73f,.105f,34);
        var values=Enumerable.Range(0,4).Select(i=>Line("詳情"+i,.608f-.114f*i,.106f,35)).ToArray();
        var count=Line("範圍",.155f,.096f,30);
        var newer=ButtonAt(card,"Newer","較新一場",.05f,.018f,.31f,.146f,new Color32(223,235,183,255));
        var older=ButtonAt(card,"Older","較早一場",.69f,.018f,.95f,.146f,new Color32(223,235,183,255));
        ButtonAt(card,"CloseLocal","返回列表",.36f,.018f,.64f,.146f,new Color32(255,227,143,255))
            .onClick.AddListener(()=>Destroy(card.gameObject));
        int index=0;
        void Render(){
            newer.interactable=index>0;
            older.interactable=index+1<sessions.Length;
            if(sessions.Length==0){
                values[0].text="這台裝置沒有可查看的有效場次";
                values[1].text="雲端摘要不含逐題紀錄，無法還原。";
                return;
            }
            var session=sessions[index];var r=session.result;
            var end=DateTimeOffset.FromUnixTimeMilliseconds(session.endedAtUnixMs).ToLocalTime();
            date.text=$"{end:yyyy/MM/dd HH:mm:ss}　{r.ScoreLabel}　"+(r.requiresReceipt?"預估金幣":"金幣")+$" +{r.coins}";
            values[0].text=$"有效 {r.validResponseCount}　排除 {r.excludedResponseCount}　漏答 {r.omissionCount}";
            values[1].text=$"成功 {r.correctCount}　錯誤 {r.incorrectCount}　練習 {r.practiceTrialCount}";
            string Sec(float ms)=>ms>0?(ms/1000f).ToString("0.00")+" 秒":"—";
            float Metric(string id)=>r.metrics?.FirstOrDefault(m=>m.key==id)?.value??0;
            values[2].text="答對時間中位數　"+Sec(r.medianCorrectReactionTimeMs);
            values[3].text="請比較同一難度的遊戲，不能用來診斷。";
            if(game==0){
                float hi=Metric("high_interference_median_rt"),lo=Metric("low_interference_median_rt");
                values[2].text="高干擾 "+Sec(hi)+"　低干擾 "+Sec(lo);
                values[3].text="正答中位數差（高減低）　"+(hi>0&&lo>0?((hi-lo)/1000f).ToString("0.00")+" 秒":"—");
            }else if(game==1){
                values[2].text="完成總時間　"+Sec(Metric("trail_total_completion_time"));
                values[3].text="順序錯誤　"+(r.metrics?.Any(m=>m.key=="trail_sequence_error_count")==true?Metric("trail_sequence_error_count")+" 次":"—");
            }else if(game==2){
                values[2].text="最少步數達成率　"+(r.correctCount>0&&r.metrics?.Any(m=>m.key=="planning_optimal_solution_rate")==true?Metric("planning_optimal_solution_rate").ToString("0.#")+"%":"—");
                values[3].text="首次操作前中位時間　"+Sec(Metric("planning_median_initial_thinking_time"));
            }
            count.text=$"第 {index+1} / {sessions.Length} 場　｜　近 500 筆中 V5 有效場次";
        }
        newer.onClick.AddListener(()=>{index--;Render();});
        older.onClick.AddListener(()=>{index++;Render();});
        Render();
    }
    void RefreshTrend()
    {
        if(!chart) return;
        var values=CognitiveAssessmentService.BuildDailyTrend(null,days,selectedGame<0?null:GameIds[selectedGame]);
        chart.SetValues(values,new Color(.81f,.37f,.43f));
        int count=values.Count(v=>!float.IsNaN(v));
        summary.text=selectedGame<0?"全部遊戲":Titles[selectedGame];
        var today=DateTime.UtcNow.AddHours(8).Date;
        var history=V5Score.Comparable(CognitiveAssessmentService.GetStatisticsHistory(),GameIds[selectedGame])
            .Where(s=>V5Score.Day(s.endedAtUnixMs)>=today.AddDays(1-days) && V5Score.Day(s.endedAtUnixMs)<=today).ToList();
        int active=history.Select(s=>V5Score.Day(s.endedAtUnixMs)).Where(d=>d>=today.AddDays(-6)).Distinct().Count();
        if(summaryValues!=null){summaryValues[0].text=count+" 天";summaryValues[1].text=history.Count+" 場";summaryValues[2].text=active+" 天";}
        rangeCaption.text=(days-1)+" 天前";
        string level=history.Count>0 && history[0].result.level>0?$"第 {history[0].result.level} 關　":"";
        string change="滿 10 場比較前後各 5 場";
        if(history.Count>=10){
            float Med(int skip)=>V5Score.Median(history.Skip(skip).Take(5).Select(s=>s.result.performanceScore));
            change=$"前五場 {Med(5):0.#} → 近五場 {Med(0):0.#}（{Med(0)-Med(5):+0.#;-0.#;0} 分）";
        }
        trendStatus.text="V5 本機｜"+level+"每日中位數（台北）　"+(count==0?"尚無有效紀錄":change);
        for(int i=0;i<3;i++) pages[0].transform.Find("Range"+i).GetComponent<Image>().color=new[]{7,30,90}[i]==days?teal:colors[0];
    }
    RectTransform Panel(Transform parent,string name,Color color,float x,float y,float xx,float yy)
    {
        var go=new GameObject(name,typeof(RectTransform),typeof(Image)); go.transform.SetParent(parent,false);
        var r=(RectTransform)go.transform; Rect(r,x,y,xx,yy); var image=go.GetComponent<Image>();image.color=color;image.sprite=panelSkin;image.type=Image.Type.Sliced;image.pixelsPerUnitMultiplier=2;
        return r;
    }
    TMP_Text Label(Transform parent,string name,string value,float size,float x,float y,float xx,float yy,bool bold=false)
    {
        var go=new GameObject(name,typeof(RectTransform),typeof(TextMeshProUGUI)); go.transform.SetParent(parent,false);
        size=Mathf.Max(30,size);
        var t=go.GetComponent<TextMeshProUGUI>(); t.font=font; t.text=value; t.fontSize=size; t.color=ink;
        t.fontStyle=bold?FontStyles.Bold:FontStyles.Normal; t.alignment=TextAlignmentOptions.MidlineLeft;
        t.enableAutoSizing=false;t.fontSizeMin=size;t.fontSizeMax=size;t.raycastTarget=false;
        Rect(t.rectTransform,x,y,xx,yy); return t;
    }
    Button ButtonAt(Transform parent,string name,string title,float x,float y,float xx,float yy,Color color)
    {
        var r=Panel(parent,name,color,x,y,xx,yy); var b=r.gameObject.AddComponent<Button>();b.targetGraphic=r.GetComponent<Image>();
        var t=Label(r,"Label",title,24,.04f,.04f,.96f,.96f,true);t.alignment=TextAlignmentOptions.Center;return b;
    }
    void AddIcon(Transform p,string n,Sprite s,float x,float y,float xx,float yy){var go=new GameObject(n,typeof(RectTransform),typeof(Image));go.transform.SetParent(p,false);Rect((RectTransform)go.transform,x,y,xx,yy);var image=go.GetComponent<Image>();image.sprite=s;image.preserveAspect=true;image.raycastTarget=false;}
    void LateUpdate(){if(!idCanvas){var c=UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include).FirstOrDefault(x=>x.name=="LTC Player ID Canvas");if(c){idCanvas=c.gameObject;idWasActive=idCanvas.activeSelf;}}if(idCanvas)idCanvas.SetActive(idWasActive);}
    static void Rect(RectTransform r,float x,float y,float xx,float yy)
    { r.anchorMin=new Vector2(x,y);r.anchorMax=new Vector2(xx,yy);r.offsetMin=Vector2.zero;r.offsetMax=Vector2.zero; }
}
