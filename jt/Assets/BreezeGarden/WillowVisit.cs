using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using LTC.Identity;
public partial class BreezeMeadow {
 [System.NonSerialized] MeadowUI.Reply visit;
 bool Guest=>Application.isPlaying&&visit?.Pets!=null;
 int balls;
 bool saving;
 string FileName=>System.IO.Path.Combine(Application.persistentDataPath,"Willow-"+System.Uri.EscapeDataString(PlayerIdentityService.Current.StableLocalPlayerKey)+".json");
 bool CloudPiece(Piece p)=>!Guest&&PlayerIdentityService.Current.IsReady&&p.itemCode=="G_BALL";
 void LoadGarden(CloudPlacement[] items){
 if(active>=0)FinishEdit(false);
 foreach(var o in decor){spawned.Remove(o);Destroy(o);}
 decor.Clear();layout=new Layout();
 foreach(var a in items??System.Array.Empty<CloudPlacement>()){
 if(a==null||System.Array.IndexOf(codes,a.itemCode)<0)continue;
 layout.items.Add(new Piece{x=a.x,y=a.y,itemCode=a.itemCode,cloud=a});
 }
 if(!Guest&&System.IO.File.Exists(FileName)){
 var saved=JsonUtility.FromJson<Layout>(System.IO.File.ReadAllText(FileName));
 foreach(var f in saved.items)if(!CloudPiece(f))layout.items.Add(f);
 }
 foreach(var f in layout.items)Place(f);
 for(int i=0;i<Count;i++){
 if(!Owned(i)||Open(walk[i],i))continue;
 for(int j=0;j<384;j++){
 var q=Cell((j*37+11)%24,((j*37+179)%384)/24);
 if(Open(q,i)){walk[i]=q;break;}
 }}
 }
 void SaveLocal(){
 if(Guest)return;
 var local=new Layout();
 foreach(var p in layout.items)if(!CloudPiece(p))local.items.Add(p);
 System.IO.File.WriteAllText(FileName,JsonUtility.ToJson(local));
 }
 void SaveBall(){
 if(Guest||saving)return;
 var request=draft.cloud??new CloudPlacement{itemCode=draft.itemCode,id=System.Guid.NewGuid().ToString()};
 draft.cloud=request;request.x=draft.x;request.y=draft.y;
 saving=true;
 StartCoroutine(CloudSaveClient.Place(request,(value,error)=>{
 saving=false;
 if(value==null){FinishEdit(false);Notify(error);Sync();return;}
 draft.cloud=value;FinishEdit(true,false,true);
 }));
 }
 void VisitUI(){
 var g=new GameObject("Visit HUD",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
 g.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
 var scale=g.GetComponent<CanvasScaler>();scale.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
 scale.referenceResolution=new Vector2(1366,768);scale.matchWidthOrHeight=.5f;
 MeadowUI.VisitControls(g.transform);
 }
 void VisitCamera(Pointer pointer,Vector2 pt,Vector3 p){
 if(pointer.press.wasPressedThisFrame&&pt.y>Screen.height*.16f&&pt.y<Screen.height*.85f){pan=true;start=p;}
 if(!pointer.press.isPressed)pan=false;
 if(pan)focus+=start-p;
 if(Mouse.current!=null)zoom=Mathf.Clamp(zoom-Mouse.current.scroll.ReadValue().y*.004f,3,8);
 focus.x=Mathf.Clamp(focus.x,-12,25);focus.z=Mathf.Clamp(focus.z,-8,8);
 eye.orthographicSize=Mathf.Min(zoom,15/eye.aspect);
 eye.transform.position=new Vector3(0,10.72f,-12.43f)+focus;
 }
}
