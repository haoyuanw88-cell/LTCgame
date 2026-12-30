using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using LTC.Identity;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Grid coordinates are integers measured from the entire grass renderer's lower-left.
// Camera movement never participates in the saved coordinate system.
// Run after PetGardenPanels and PetCollectionBook.Start, before the first render.
[DefaultExecutionOrder(200)]
public sealed class GardenFurnitureController : MonoBehaviour
{
    public static bool Editing { get; private set; }
    public static bool FurnitureMenuOpen { get; private set; }
    const int Columns = 24;
    int Rows;
    Transform canvas;
    Camera cam;
    Bounds grass;
    Vector2 cell;
    Sprite ball;
    TMP_FontAsset font;
    TMP_Text status;
    GameObject toolbar, grid;
    GameObject world;
    readonly List<CloudPlacement> placements = new List<CloudPlacement>();
    CloudPlacement draft;
    SpriteRenderer preview;
    int quantity;
    readonly Dictionary<string,int> inventory = new Dictionary<string,int>();
    readonly List<GardenFurnitureDefinition> catalogue = new List<GardenFurnitureDefinition>();
    GardenFurnitureDefinition fallback;
    bool ready, busy, dragging;
    int epoch;
    IPlayerIdentityProvider identity;
    Button saveButton;
    GameObject chooser, actions;
    Sprite circleSprite;
    Texture2D circleTexture;
    Sprite gridSprite;
    Texture2D gridTexture;
    readonly List<SpriteRenderer> gridLines = new List<SpriteRenderer>();
    Transform furnitureUi;
    Transform popup;
    GameObject editLauncher;
    Material gridMaterial;
    Vector3 previousCameraPosition;
    float previousCameraSize;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { Editing = false; FurnitureMenuOpen = false; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Initialize()
    {
        SceneManager.sceneLoaded -= Loaded;
        SceneManager.sceneLoaded += Loaded;
        Loaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }
    static void Loaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "PetGarden" && !FindFirstObjectByType<GardenFurnitureController>())
            new GameObject("Garden Furniture").AddComponent<GardenFurnitureController>();
    }
    void Start()
    {
        canvas = GameObject.Find("Pet Garden UI")?.transform;
        if (!canvas) { Debug.LogError("Pet Garden UI unavailable"); return; }
        font = Resources.Load<TMP_FontAsset>("Shop/KAIU_Dynamic");
        if(MeadowUI.VisitData==null)StyleNavigation();
        cam = Camera.main;
        var drag = cam ? cam.GetComponent<PetGardenCameraDrag>() : null;
        if (!drag || !drag.BackgroundRenderer) { Debug.LogError("Garden grass bounds unavailable"); return; }
        grass = drag.BackgroundRenderer.bounds;
        float side = grass.size.x / Columns;
        cell = new Vector2(side, side);
        Rows = Mathf.Min(16, Mathf.FloorToInt(grass.size.y / side));
        ball = Resources.Load<Sprite>("GardenV3/ball");
        catalogue.AddRange(Resources.LoadAll<GardenFurnitureDefinition>("GardenV3").Where(d=>!string.IsNullOrEmpty(d.itemCode)));
        if(!catalogue.Any(d=>d.itemCode=="G_BALL"))
        {fallback=ScriptableObject.CreateInstance<GardenFurnitureDefinition>();fallback.itemCode="G_BALL";fallback.displayName="快樂球";fallback.icon=ball;catalogue.Add(fallback);}
        world = new GameObject("Saved garden furniture");
        world.transform.SetParent(transform);
        if(MeadowUI.VisitData!=null){
            foreach(var item in MeadowUI.VisitData.Placements??new CloudPlacement[0]){
                item.id="Visit-"+placements.Count;
                placements.Add(item);
            }
            Render();
            MeadowUI.VisitControls(canvas);
            enabled=false;
            return;
        }
        BuildControls(); BuildGrid();
        identity = PlayerIdentityService.Current;
        identity.IdentityChanged += IdentityChanged;
        IdentityChanged();
    }
    void IdentityChanged()
    {
        epoch++; ready = false; quantity = 0; inventory.Clear(); placements.Clear(); draft = null;
        SetEditing(false); Render();
        StartCoroutine(Reload(epoch));
    }
    IEnumerator Reload(int generation)
    {
        CloudSaveSnapshot value = null; string error = null;
        yield return CloudSaveClient.Read((data, message) => { value = data; error = message; });
        if (!this || generation != epoch) yield break;
        if (value == null) { status.text = error; yield break; }
        quantity = (value.inventory ?? Array.Empty<CloudInventory>()).Where(i => i.itemCode == "G_BALL").Sum(i => i.quantity);
        inventory.Clear();foreach(var item in value.inventory??Array.Empty<CloudInventory>())inventory[item.itemCode]=item.quantity;
        placements.Clear(); placements.AddRange(value.placements ?? Array.Empty<CloudPlacement>());
        ready = true; Render(); status.text = "快樂球：可放置 " + Available + " 顆";
    }
    int Available => Mathf.Max(0, quantity - placements.Count(p => p.itemCode == "G_BALL"));
    Vector3 Position(int x, int y) => new Vector3(grass.min.x + (x + .5f) * cell.x, grass.min.y + (y + .5f) * cell.y, 0);
    int Remaining(string code) => Mathf.Max(0,(inventory.TryGetValue(code,out var owned)?owned:0)-placements.Count(p=>p.itemCode==code));
    SpriteRenderer MakeBall(string name, Vector3 position,string code="G_BALL")
    {
        var go = new GameObject(name, typeof(SpriteRenderer)); go.transform.SetParent(world.transform);
        go.transform.position = position;
        var sprite=catalogue.FirstOrDefault(d=>d.itemCode==code)?.icon;
        var renderer = go.GetComponent<SpriteRenderer>(); renderer.sprite = sprite; renderer.sortingOrder = 5;
        if (sprite) go.transform.localScale = Vector3.one * (Mathf.Min(cell.x, cell.y) * .9f / Mathf.Max(sprite.bounds.size.x, sprite.bounds.size.y));
        return renderer;
    }
    void Render()
    {
        if (!world) return;
        foreach (Transform child in world.transform) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
        preview = null;
        foreach (var p in placements.Where(p => catalogue.Any(d=>d.itemCode==p.itemCode)))
            if (draft == null || p.id != draft.id) MakeBall(p.id, Position(p.x, p.y),p.itemCode);
        if (draft != null) { preview = MakeBall("Placement preview", Position(draft.x, draft.y),draft.itemCode); preview.color = new Color(.35f,1f,.35f,.85f); }
        if(actions) actions.SetActive(Editing && draft != null);
    }
    void BuildGrid()
    {
        if(grid){grid.SetActive(false);Destroy(grid);}
        gridLines.Clear();
        grid = new GameObject("Square grass grid origin bottom left"); grid.transform.SetParent(transform);
        gridTexture=new Texture2D(1,1,TextureFormat.RGBA32,false);gridTexture.SetPixel(0,0,Color.white);gridTexture.Apply();
        gridSprite=Sprite.Create(gridTexture,new Rect(0,0,1,1),Vector2.one*.5f,1);
        for (int i = 0; i <= Columns + Rows + 1; i++)
        {
            var line = new GameObject("Grid line", typeof(SpriteRenderer)); line.transform.SetParent(grid.transform);
            var renderer=line.GetComponent<SpriteRenderer>();renderer.sprite=gridSprite;renderer.sortingOrder=3;renderer.color=new Color(.30f,.39f,.17f,.58f);gridLines.Add(renderer);
            bool vertical = i <= Columns; int n = vertical ? i : i - Columns - 1;
            line.transform.position=new Vector3(grass.min.x+(vertical?n*cell.x:Columns*cell.x*.5f),grass.min.y+(vertical?Rows*cell.y*.5f:n*cell.y),0);
        }
        UpdateGridWidth();
        grid.SetActive(false);
    }
    void UpdateGridWidth()
    {
        // Never let a grid line become subpixel: thin world-space lines disappeared at certain zoom levels.
        float width=cam.orthographicSize*2f/Mathf.Max(1,cam.pixelHeight)*1.5f;
        for(int i=0;i<gridLines.Count;i++)if(gridLines[i])gridLines[i].transform.localScale=i<=Columns?new Vector3(width,Rows*cell.y,1):new Vector3(Columns*cell.x,width,1);
    }
    void SetEditing(bool value)
    {
        if(cam && value != Editing)
        {
            if(value)
            {
                previousCameraPosition=cam.transform.position;previousCameraSize=cam.orthographicSize;
                cam.transform.position=new Vector3(grass.center.x,grass.center.y,previousCameraPosition.z);
                cam.orthographicSize=Mathf.Max(grass.extents.y,grass.extents.x/cam.aspect)*1.45f;
            }
            else {cam.transform.position=previousCameraPosition;cam.orthographicSize=previousCameraSize;}
        }
        Editing = value; dragging = false;
        if (grid) grid.SetActive(value);
        if (toolbar) toolbar.SetActive(value);
        UpdateVisibility();
        if (!value) { CloseChooser(); draft = null; Render(); }
    }
    void Update()
    {
        if (!Editing || busy || !ready || !cam || (chooser && chooser.activeSelf)) return;
        bool down=false, held=false, up=false; Vector2 pointer=Vector2.zero;
        if (Touchscreen.current != null && (Touchscreen.current.primaryTouch.press.isPressed || Touchscreen.current.primaryTouch.press.wasReleasedThisFrame))
        { var t=Touchscreen.current.primaryTouch; pointer=t.position.ReadValue(); down=t.press.wasPressedThisFrame; held=t.press.isPressed; up=t.press.wasReleasedThisFrame; }
        else if (Mouse.current != null) { var m=Mouse.current; pointer=m.position.ReadValue(); down=m.leftButton.wasPressedThisFrame; held=m.leftButton.isPressed; up=m.leftButton.wasReleasedThisFrame; }
        var hits = new List<RaycastResult>();
        if (EventSystem.current) EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current){position=pointer}, hits);
        if (down && hits.Count==0)
        {
            Vector3 point = cam.ScreenToWorldPoint(new Vector3(pointer.x,pointer.y,-cam.transform.position.z));
            int x=Mathf.FloorToInt((point.x-grass.min.x)/cell.x), y=Mathf.FloorToInt((point.y-grass.min.y)/cell.y);
            if (draft==null)
            {
                var found=placements.FirstOrDefault(p=>catalogue.Any(d=>d.itemCode==p.itemCode) && p.x==x && p.y==y);
                if (found!=null) { draft=JsonUtility.FromJson<CloudPlacement>(JsonUtility.ToJson(found)); Render(); }
            }
            dragging=draft!=null;
        }
        if (dragging && (held||up) && draft!=null)
        {
            Vector3 point=cam.ScreenToWorldPoint(new Vector3(pointer.x,pointer.y,-cam.transform.position.z));
            draft.x=Mathf.Clamp(Mathf.FloorToInt((point.x-grass.min.x)/cell.x),0,Columns-1);
            draft.y=Mathf.Clamp(Mathf.FloorToInt((point.y-grass.min.y)/cell.y),0,Rows-1);
            if(preview) {preview.transform.position=Position(draft.x,draft.y);preview.color=new Color(.35f,1f,.35f,.85f);}
            status.text="格子 ("+draft.x+", "+draft.y+") · "+(Valid()?"按下方勾勾確認位置":"此格已有家具，請換一格");
        }
        if(up)dragging=false;
        if(saveButton)saveButton.interactable=draft!=null&&Valid();
    }
    void LateUpdate()
    {
        UpdateVisibility();
        if(Editing && cam)UpdateGridWidth();
        if(!actions || !actions.activeSelf || !preview || !cam)return;
        var root=(RectTransform)furnitureUi;
        var screen=cam.WorldToScreenPoint(preview.transform.position);
        var uiCanvas=furnitureUi.GetComponent<Canvas>();
        Vector2 local;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(root,screen,uiCanvas.renderMode==RenderMode.ScreenSpaceOverlay?null:uiCanvas.worldCamera,out local);
        var controls=(RectTransform)actions.transform;
        var margin=controls.rect.size*.5f+Vector2.one*12f;
        var bounds=root.rect;
        // Flip above the furniture near the bottom dock, then constrain both buttons.
        float bottom=bounds.yMin+bounds.height*.18f+margin.y;
        float y=local.y-55f<bottom?local.y+55f:local.y-55f;
        controls.anchoredPosition=new Vector2(
            Mathf.Clamp(local.x,bounds.xMin+margin.x,bounds.xMax-margin.x),
            Mathf.Clamp(y,bottom,bounds.yMax-margin.y));
    }
    bool Valid() => draft!=null && draft.x>=0 && draft.y>=0 && draft.x<Columns && draft.y<Rows && !placements.Any(p=>p.id!=draft.id&&p.x==draft.x&&p.y==draft.y);
    void NewFurniture(string code)
    {
        if(!ready||busy||Remaining(code)<=0){status.text="沒有未放置的家具，請先到商店購買";return;}
        for(int y=0;y<Rows;y++)for(int x=0;x<Columns;x++)if(!placements.Any(p=>p.x==x&&p.y==y))
        {draft=new CloudPlacement{id=Guid.NewGuid().ToString(),itemCode=code,x=x,y=y};CloseChooser();Render();status.text="拖曳家具到格子，按勾確認，按叉取消";return;}
        status.text="目前沒有空格可以放置家具";
    }
    IEnumerator Save()
    {
        if(busy||!Valid())yield break; busy=true; saveButton.interactable=false;
        int generation=epoch; var request=JsonUtility.FromJson<CloudPlacement>(JsonUtility.ToJson(draft));
        CloudPlacement result=null;string error=null;
        yield return CloudSaveClient.Place(request,(value,message)=>{result=value;error=message;});
        busy=false;if(!this||generation!=epoch)yield break;
        if(result==null){status.text=error+"；可按勾重試";yield break;}
        placements.RemoveAll(p=>p.id==result.id);placements.Add(result);draft=null;Render();
        status.text="已儲存到雲端 · 可放置 "+Available+" 顆";
    }
    void OnDestroy()
    {
        Editing=false;FurnitureMenuOpen=false;if(identity!=null)identity.IdentityChanged-=IdentityChanged;
        if(gridMaterial)Destroy(gridMaterial);
        if(circleSprite)Destroy(circleSprite);
        if(circleTexture)Destroy(circleTexture);
        if(fallback)Destroy(fallback);
        if(gridSprite)Destroy(gridSprite);if(gridTexture)Destroy(gridTexture);
        if(furnitureUi)Destroy(furnitureUi.gameObject);
    }
    static readonly string[] Launchers={"Pet Management Button","背包按鈕","圖鑑按鈕","Return Main Menu Button"};
    bool? lastHidden;
    void UpdateVisibility()
    {
        if(!canvas||!furnitureUi)return;
        if(!popup)popup=canvas.Find("寵物視窗遮罩");
        bool modal=PetCollectionBook.ModalOpen||(popup&&popup.gameObject.activeInHierarchy);
        if(furnitureUi.gameObject.activeSelf==modal)furnitureUi.gameObject.SetActive(!modal);
        bool hidden=modal||Editing;
        if(lastHidden==hidden)return;
        lastHidden=hidden;
        editLauncher.SetActive(!hidden);
        foreach(var id in Launchers)
        {
            var target=canvas.Find(id);
            if(target)target.gameObject.SetActive(!hidden);
        }
        var title=canvas.Find("Garden title");
        if(title)title.gameObject.SetActive(!hidden);
    }
    internal static void StyleLauncher(Button button,int i)
    {
        var target=(RectTransform)button.transform;
        button.image.sprite=Resources.Load<Sprite>("GardenV3/cream");
        button.image.preserveAspect=false;
        if(i<3)Place(target,.03f+i*.325f,.035f,.32f+i*.325f,.17f);
        else Place(target,.80f,.85f,.98f,.96f);
        foreach(var label in target.GetComponentsInChildren<TMP_Text>(true)){
            Place(label.rectTransform,i==1?.28f:.10f,.17f,.90f,.83f);
            label.alignment=TextAlignmentOptions.Center;
            label.fontSizeMax=i==3?32:40;label.fontSizeMin=22;label.enableAutoSizing=true;
            label.textWrappingMode=TextWrappingModes.NoWrap;
            label.overflowMode=TextOverflowModes.Ellipsis;
        }
    }
    void StyleNavigation()
    {
        foreach(int i in new[]{0,3}){
            var target=canvas.Find(Launchers[i]);
            if(target)StyleLauncher(target.GetComponent<Button>(),i);
        }
        var title=Panel(canvas,"Garden title","cream",.02f,.82f,.30f,.98f);
        Label(title,"寵物花園",42);
    }
    void BuildControls()
    {
        var root=new GameObject("Furniture UI overlay",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
        furnitureUi=root.transform;
        var overlay=root.GetComponent<Canvas>();overlay.renderMode=RenderMode.ScreenSpaceOverlay;overlay.sortingOrder=32000;
        var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1600,900);scaler.matchWidthOrHeight=.5f;
        var launch=Button(furnitureUi,"佈置花園",.79f,.20f,.98f,.30f,()=>{
            if(busy)return; SetEditing(!Editing); if(Editing){ready=false;StartCoroutine(Reload(epoch));}
        });
        editLauncher=launch.gameObject;
        toolbar=new GameObject("Decoration toolbar",typeof(RectTransform));
        toolbar.transform.SetParent(furnitureUi,false);
        // Editing zoom leaves the lower 15% clear of the placement grid.
        Place((RectTransform)toolbar.transform,.215f,.018f,.785f,.138f);
        Button(toolbar.transform,"挑選家具",0,0,.48f,1,()=>{if(busy)return;if(!ready){status.text="正在讀取家具，請稍候";return;}if(draft!=null){status.text="請先按家具下方的勾或叉";return;}OpenChooser();});
        Button(toolbar.transform,"完成佈置",.52f,0,1,1,()=>{if(!busy)SetEditing(false);});
        var hint=Panel(furnitureUi,"Garden status","cream",.32f,.87f,.78f,.95f);
        hint.GetComponent<Image>().color=Color.clear;
        status=Label(hint,"正在讀取花園存檔…",28);
        status.richText=false;
        toolbar.SetActive(false);
        BuildActions();
    }
    void OpenChooser()
    {
        if(chooser)Destroy(chooser);
        FurnitureMenuOpen=true;dragging=false;
        chooser=new GameObject("Furniture chooser",typeof(RectTransform),typeof(Image));chooser.transform.SetParent(furnitureUi,false);
        Place((RectTransform)chooser.transform,0,0,1,1);chooser.GetComponent<Image>().color=new Color(.13f,.16f,.09f,.65f);
        var panel=Panel(chooser.transform,"Furniture selection","panel",.12f,.07f,.88f,.93f);
        var fitter=panel.gameObject.AddComponent<AspectRatioFitter>();fitter.aspectMode=AspectRatioFitter.AspectMode.FitInParent;fitter.aspectRatio=1.5f;
        // Fit inside an explicit safe area, rather than letting the frame reach screen edges.
        var safe=new GameObject("Modal safe area",typeof(RectTransform));safe.transform.SetParent(chooser.transform,false);Place((RectTransform)safe.transform,.10f,.05f,.90f,.95f);panel.SetParent(safe.transform,false);
        var title=Label(panel,"挑選家具",44);Place(title.rectTransform,.14f,.79f,.86f,.93f);
        Button(panel,"關閉",.70f,.055f,.92f,.19f,CloseChooser);
        ShowFurniturePage(panel,0);
    }
    void CloseChooser(){FurnitureMenuOpen=false;if(chooser)chooser.SetActive(false);}
    void ShowFurniturePage(Transform panel,int page)
    {
        var previous=panel.Find("Furniture page");if(previous){previous.gameObject.SetActive(false);Destroy(previous.gameObject);}
        var pageRoot=new GameObject("Furniture page",typeof(RectTransform));pageRoot.transform.SetParent(panel,false);Place((RectTransform)pageRoot.transform,0,.20f,1,.79f);
        for(int slot=0;slot<3;slot++)
        {
            int index=page*3+slot;if(index>=catalogue.Count)break;
            var item=catalogue[index];float left=.04f+slot*.32f;
            int owned=inventory.TryGetValue(item.itemCode,out var total)?total:0;
            FurnitureCard(pageRoot.transform,item.displayName,item.icon,Remaining(item.itemCode),left,.18f,left+.29f,.98f,()=>NewFurniture(item.itemCode),owned>0);
        }
        if(page>0)Button(pageRoot.transform,"上一頁",.05f,0,.32f,.17f,()=>ShowFurniturePage(panel,page-1));
        if((page+1)*3<catalogue.Count)Button(pageRoot.transform,"下一頁",.66f,0,.93f,.17f,()=>ShowFurniturePage(panel,page+1));
    }
    void FurnitureCard(Transform parent,string name,Sprite sprite,int count,float x0,float y0,float x1,float y1,UnityEngine.Events.UnityAction choose,bool owned)
    {
        var card=Panel(parent,name,"panel",x0,y0,x1,y1);
        var icon=Panel(card,"Icon","ball",.20f,.39f,.80f,.93f).GetComponent<Image>();icon.sprite=sprite;icon.preserveAspect=true;
        var caption=Label(card,name+"\n可放置 "+count,26);Place(caption.rectTransform,.08f,.23f,.92f,.43f);
        var button=Button(card,count>0?"選擇":owned?"已全部放置":"尚未持有",.06f,.025f,.94f,.23f,choose);button.interactable=count>0;
    }
    void BuildActions()
    {
        circleTexture=new Texture2D(96,96,TextureFormat.RGBA32,false);
        for(int y=0;y<96;y++)for(int x=0;x<96;x++)
        {float distance=Vector2.Distance(new Vector2(x+.5f,y+.5f),new Vector2(48,48));Color ink=distance>43?new Color(.43f,.29f,.15f):distance>40?new Color(.83f,.65f,.38f):new Color(1f,.94f,.77f);ink.a=Mathf.Clamp01(47.5f-distance);circleTexture.SetPixel(x,y,ink);}
        circleTexture.Apply();circleSprite=Sprite.Create(circleTexture,new Rect(0,0,96,96),Vector2.one*.5f,100);
        actions=new GameObject("Confirm or cancel furniture",typeof(RectTransform));actions.transform.SetParent(furnitureUi,false);
        var rect=(RectTransform)actions.transform;rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;rect.sizeDelta=new Vector2(120,52);
        saveButton=RoundAction("Confirm",-32,new Color(.28f,.56f,.27f),()=>StartCoroutine(Save()),true);
        RoundAction("Cancel",32,new Color(.75f,.34f,.26f),()=>{if(!busy){draft=null;Render();status.text="已取消，原本位置不變";}},false);
        actions.SetActive(false);
    }
    Button RoundAction(string name,float x,Color color,UnityEngine.Events.UnityAction action,bool check)
    {
        var go=new GameObject(name,typeof(RectTransform),typeof(Image),typeof(Button));go.transform.SetParent(actions.transform,false);
        var r=(RectTransform)go.transform;r.sizeDelta=new Vector2(52,52);r.anchoredPosition=new Vector2(x,0);
        var image=go.GetComponent<Image>();image.sprite=circleSprite;image.color=Color.white;
        var button=go.GetComponent<Button>();button.onClick.AddListener(action);
        // Draw symbols as UI strokes so they do not depend on font glyph coverage.
        Stroke(go.transform,check?new Vector2(-7,-2):Vector2.zero,check?17:28,check?-45:45);
        Stroke(go.transform,check?new Vector2(5,2):Vector2.zero,check?28:28,check?48:-45);
        foreach(Transform stroke in go.transform)stroke.GetComponent<Image>().color=color;
        return button;
    }
    void Stroke(Transform parent,Vector2 position,float length,float angle)
    {
        var go=new GameObject("Symbol",typeof(RectTransform),typeof(Image));go.transform.SetParent(parent,false);
        var rect=(RectTransform)go.transform;rect.sizeDelta=new Vector2(length,4);rect.anchoredPosition=position;rect.localRotation=Quaternion.Euler(0,0,angle);
        go.GetComponent<Image>().raycastTarget=false;
    }
    Transform Panel(Transform parent,string name,string asset,float x0,float y0,float x1,float y1)
    {
        var go=new GameObject(name,typeof(RectTransform),typeof(Image));go.transform.SetParent(parent,false);
        var image=go.GetComponent<Image>();image.sprite=Resources.Load<Sprite>("GardenV3/"+asset);
        // Keep the painted bounds aligned with the anchored text and tap area.
        image.preserveAspect=false;
        Place((RectTransform)go.transform,x0,y0,x1,y1);return go.transform;
    }
    TMP_Text Label(Transform parent,string value,int size)
    {
        var go=new GameObject("Label",typeof(RectTransform),typeof(TextMeshProUGUI));go.transform.SetParent(parent,false);
        var text=go.GetComponent<TMP_Text>();text.font=font;text.text=value;text.fontSize=size;text.color=new Color(.34f,.22f,.13f);
        text.alignment=TextAlignmentOptions.Center;text.raycastTarget=false;text.enableAutoSizing=true;text.fontSizeMin=Mathf.Min(21,size);text.fontSizeMax=size;
        text.overflowMode=TextOverflowModes.Ellipsis;
        Place(text.rectTransform,.08f,.12f,.92f,.88f);return text;
    }
    Button Button(Transform parent,string value,float x0,float y0,float x1,float y1,UnityEngine.Events.UnityAction action,string asset="cream")
    {
        var t=Panel(parent,value,asset,x0,y0,x1,y1);var b=t.gameObject.AddComponent<Button>();b.onClick.AddListener(action);Label(t,value,26);return b;
    }
    static void Place(RectTransform r,float x0,float y0,float x1,float y1)
    {r.anchorMin=new Vector2(x0,y0);r.anchorMax=new Vector2(x1,y1);r.offsetMin=r.offsetMax=Vector2.zero;}
}
