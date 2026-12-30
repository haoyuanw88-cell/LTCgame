using UnityEngine;
using LTC.Identity;
using static UnityEngine.Mathf;
public partial class BreezeMeadow {
 PetCollectionBook album;
 bool catalogue,drag,ready;
 string account;
 int active=-1;
 Piece draft;
 int[] quantity=new int[3];
 bool Owned(int i)=>Guest?System.Array.IndexOf(visit.Pets,LTCPetCollectionService.ItemCode(ids[i]))>=0:!Application.isPlaying?i<3:ready&&LTCPetCollectionService.IsOwned(ids[i]);
 void Sync(){
 if(Guest)return;
 var user=PlayerIdentityService.Current;
 account=user.IsReady?user.AccessToken:"";
 ready=!user.IsReady;
 ring=menu=false;held=pressed=-1;RestoreBall();
 if(ready){LoadGarden(null);return;}
 string token=account;
 StartCoroutine(CloudSaveClient.Read((data,error)=>{
 if(token!=account)return;
 if(data==null){Notify("讀取失敗，按找寵物重試");return;}
 PetHungerService.ApplyCloudSave(data);
 LTCPetCollectionService.ApplyCloudSave(data);
 balls=0;
 System.Array.Clear(quantity,0,3);
 foreach(var item in data.inventory??System.Array.Empty<CloudInventory>()){
 if(item.itemCode=="G_BALL")balls+=item.quantity;
 int k=System.Array.IndexOf(foods,item.itemCode);
 if(k>=0)quantity[k]+=item.quantity;
 }
 ready=true;LoadGarden(data.placements);
 }));
 }
 void InitPlay(){
 if(!Application.isPlaying)return;
 if(!UnityEngine.EventSystems.EventSystem.current)
 new GameObject("Willow Events",typeof(UnityEngine.EventSystems.EventSystem),typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
 visit=MeadowUI.VisitData;
 if(Guest){LoadGarden(visit.Placements);VisitUI();return;}
 album=gameObject.GetComponent<PetCollectionBook>()??gameObject.AddComponent<PetCollectionBook>();
 album.AttachGarden(transform);
 Sync();
 }
 void Hide(int i){
 pets[i].gameObject.SetActive(false);shadows[i].gameObject.SetActive(false);bowls[i].gameObject.SetActive(false);
 for(int j=0;j<4;j++)joints[i,j].gameObject.SetActive(false);
 }
 void Furniture(){
 using var r=new System.IO.BinaryReader(new System.IO.MemoryStream(Resources.Load<TextAsset>("WillowDecor").bytes));
 for(int i=0;i<4;i++){
 int n=r.ReadInt32(),count=r.ReadInt32();
 for(int j=0;j<n;j++){
 var p=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
 V(p,new Color(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()));
 r.ReadSingle();r.ReadSingle();
 }
 for(int j=0;j<count;j++)faces.Add(r.ReadInt32());
 Shape();
 }}
 int Width(Piece f)=>f.itemCode=="demo_pine"||f.itemCode=="demo_seat"?2:1;
 int Depth(Piece f)=>f.itemCode=="demo_pine"?2:1;
 Vector3 Mid(Piece f)=>Cell(f.x,f.y)+new Vector3((Width(f)-1)*.5f,0,(Depth(f)-1)*.5f);
 bool Hits(Piece f,Vector3 p){
 var d=p-Mid(f);
 return Abs(d.x)<Width(f)*.5f+.32f&&Abs(d.z)<Depth(f)*.5f+.32f;
 }
 bool Fits(Piece f){
 if(f.x<0||f.y<0||f.x+Width(f)>24||f.y+Depth(f)>16)return false;
 for(int i=0;i<Count;i++)if(Owned(i)&&Hits(f,walk[i]))return false;
 for(int j=0;j<layout.items.Count;j++){
 if(j==active)continue;
 var a=layout.items[j];
 if(f.x<a.x+Width(a)&&a.x<f.x+Width(f)&&f.y<a.y+Depth(a)&&a.y<f.y+Depth(f))return false;
 }
 return true;
 }
 void Choose(int k){
 if(Guest)return;
 if(k==0&&PlayerIdentityService.Current.IsReady&&balls<=layout.items.FindAll(v=>v.itemCode=="G_BALL").Count){catalogue=false;Notify("沒有可放置的快樂球");return;}
 var f=new Piece{itemCode=codes[k]};
 float best=float.MaxValue;int x=0,y=0;
 for(f.x=0;f.x<24;f.x++)for(f.y=0;f.y<16;f.y++){
 float d=(Mid(f)-focus).sqrMagnitude;
 if(d<best&&Fits(f)){x=f.x;y=f.y;best=d;}
 }
 if(best==float.MaxValue){Notify("沒有足夠空間");return;}
 f.x=x;f.y=y;draft=f;active=layout.items.Count;Place(f);
 catalogue=false;grid=true;focus=Mid(f);zoom=5;
 }
 void FinishEdit(bool save,bool remove=false,bool confirmed=false){
 if(draft!=null){
 if(save&&!confirmed&&!remove&&!Fits(draft)){Notify("位置重疊或超出草地");return;}
 if(save&&CloudPiece(draft)&&!confirmed){if(!remove)SaveBall();return;}
 if(remove||!save&&active==layout.items.Count){
 var o=decor[active];spawned.Remove(o);Destroy(o);decor.RemoveAt(active);
 if(remove&&active<layout.items.Count)layout.items.RemoveAt(active);
 }else if(save){
 if(active==layout.items.Count)layout.items.Add(draft);else layout.items[active]=draft;
 }else decor[active].transform.localPosition=Mid(layout.items[active]);
 if(save&&!confirmed)SaveLocal();
 }
 active=-1;draft=null;drag=grid=pan=false;
 }
 void DecorPress(Vector2 pt,Vector3 p){
 for(int j=decor.Count-1;j>=0;j--){
 var q=decor[j].transform.position;
 var f=j==active?draft:layout.items[j];
 var screen=eye.WorldToScreenPoint(q);
 float side=Screen.height/(2*eye.orthographicSize);
 if(Abs(pt.x-screen.x)>side*Width(f)*.56f||pt.y<screen.y-side*.5f||pt.y>screen.y+side*(Depth(f)==2?3:1))continue;
 if(active>=0&&active!=j)continue;
 active=j;draft=new Piece{cloud=f.cloud,x=f.x,y=f.y,itemCode=f.itemCode};
 drag=true;pan=false;original=q;return;
 }}
 void DragDecor(Vector3 p){
 var q=original+p-start;
 draft.x=Clamp(RoundToInt(q.x+12-Width(draft)*.5f),0,24-Width(draft));
 draft.y=Clamp(RoundToInt(q.z+8-Depth(draft)*.5f),0,16-Depth(draft));
 decor[active].transform.localPosition=Mid(draft);
 }
}
