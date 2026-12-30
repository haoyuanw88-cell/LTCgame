using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections.Generic;
using static UnityEngine.Mathf;

public partial class BreezeMeadow {
 [System.Serializable] public class Piece { [System.NonSerialized] public CloudPlacement cloud; public int x,y; public string itemCode; }
 [System.Serializable] class Layout { public List<Piece> items=new(); }
 Layout layout=new();
 readonly List<GameObject> decor=new();
 readonly List<Mesh> shapes=new();
 readonly Transform[] bowls=new Transform[Count];
 readonly float[] until=new float[Count], nextAct=new float[Count];
 readonly int[] act=new int[Count];
 readonly string[] codes={"G_BALL","demo_pot","demo_pine","demo_seat"};
 int tool,held=-1,selected=0;
 bool grid,pan;
 Vector3 start,original,focus;
 Vector2 down;
 float zoom=6;
 Vector3 Cell(int x,int y)=>new(x-11.5f,0,y-7.5f);
 float Road(float x)=>1.6f+Sin(.52f*x);
 bool Open(Vector3 q,int ignore=-1){
 if(q.x< -12||q.x>25||q.z<Edge(q.x)+.7f||Abs(q.z)>8)return false;
 if(q.x>12&&Abs(q.z-Road(q.x))>1.1f)return false;
 foreach(var f in layout.items)if(Hits(f,q))return false;
 for(int i=0;i<Count;i++)if(i!=ignore&&Owned(i)&&(q-walk[i]).sqrMagnitude<1.45f)return false;
 return true;
 }
 void Shape(){shapes.Add(Finish());}
 void Props(){
 Furniture();
 Ball(Vector3.up*.12f,.32f,.145f,C("4da7be"));
 for(int j=0;j<10;j++)Ball(new Vector3(.17f*Sin(j),.255f,.17f*Cos(j)),.073f,.065f,C("e59844"));Shape();
 for(int i=0;i<Count;i++)bowls[i]=Node("Snack",shapes[4],materials[0]).transform;
 
 Meals();
 
 }
 void Place(Piece f){
 int n=System.Array.IndexOf(codes,f.itemCode);
 var g=Node(f.itemCode,shapes[Max(0,n)],materials[0]);g.transform.localPosition=Mid(f);decor.Add(g);
 }
 void ActionFor(int i,int kind,float t){
 act[i]=kind;until[i]=t+(kind==1?5:9);nextAct[i]=until[i]+15+i*2;
 if(kind==2)heading[i]=180;
 if(kind==1)heading[i]=180;
 }
 void Pose(int i,float t,float u,Vector3 pos){
 if(t>=until[i])act[i]=0;
 if(t>=nextAct[i]&&held!=i&&!Frozen(i))ActionFor(i,2,t);
 bool eat=act[i]==1,sleep=act[i]==2,lift=held==i;
 bowls[i].gameObject.SetActive(eat);
 bowls[i].localPosition=pos+Vector3.back*.62f;
 bool catchBall=Paired(i)&&began>=0;
 Dine(i,eat||catchBall,t,pos);
 bool moving=!Frozen(i)&&!lift&&!eat&&!sleep;
 materials[i+1].SetFloat("_Step",moving?1:0);
 float rise=lift?1.1f:moving?.075f*Abs(Sin(u)):0;
 pets[i].localPosition=pos+Vector3.up*(rise+.02f);
 materials[i+1].SetFloat("_Sleep",sleep?1:0);
 float tilt=lift?13*Sin(t*5):moving?5*Sin(u):0;
 pets[i].localRotation=Quaternion.Euler(lift?-20:0,lift?180:heading[i],0)*Quaternion.Euler(eat?16+12*Sin(t*6):sleep?-12:-5,0,tilt)*Quaternion.Euler(-90,0,0);
 pets[i].localScale=Vector3.one*145*(sleep?1+.009f*Sin(t*3):1);
 }
 Vector3 FloorPoint(Vector2 pt){
 var ray=eye.ScreenPointToRay(pt);
 return ray.origin-ray.direction*(ray.origin.y/ray.direction.y);
 }
 void InputFrame(){
 var pointer=Pointer.current;if(pointer==null)return;
 Vector2 pt=pointer.position.ReadValue();
 var p=FloorPoint(pt);
 var user=LTC.Identity.PlayerIdentityService.Current;
 if(!Guest&&!saving&&account!=(user.IsReady?user.AccessToken:""))Sync();
 if(Guest){VisitCamera(pointer,pt,p);return;}
 if(!album||album.IsOpen||catalogue||saving)return;
 if(ring)focus=walk[selected];
 if(pointer.press.wasPressedThisFrame&&pt.y>Screen.height*.115f&&!blockedUI){
 if(ring){ring=menu=false;}
 down=pt;start=p;pan=true;
 if(grid)DecorPress(pt,p);
 if(!grid)for(int i=0;i<Count;i++){
 if(!Owned(i))continue;
 var a=eye.WorldToScreenPoint(pets[i].position+Vector3.up*.68f);
 if(Vector2.Distance(pt,a)>Screen.height*.44f/zoom)continue;
 selected=pressed=i;original=walk[i];pan=false;RestoreBall();break;
 }}
 if(pressed>=0&&Vector2.Distance(pt,down)>8){
 held=pressed;pressed=-1;ActionFor(held,0,clock);
 }
 if(held>=0)walk[held]=original+p-start;
 if(drag)DragDecor(p);
 if(pan&&Vector2.Distance(pt,down)>6)focus+=start-p;
 if(pointer.press.wasReleasedThisFrame){
 if(pressed>=0){Inspect();pressed=-1;}
 if(held>=0&&!Open(walk[held],held))walk[held]=original;
 drag=false;
 pan=false;held=-1;
 }
 if(Mouse.current!=null)zoom=Clamp(zoom-Sign(Mouse.current.scroll.ReadValue().y)*Min(.4f,Abs(Mouse.current.scroll.ReadValue().y)),3,8);
 focus.x=Clamp(focus.x,-12,25);focus.z=Clamp(focus.z,-8,8);
 eye.orthographicSize=Min(zoom,15/eye.aspect);
 eye.transform.position=new Vector3(0,10.72f,-12.43f)+focus;
 materials[0].SetFloat("_Grid",grid?1:0);
 materials[0].SetVector("_Foot",draft==null?Vector4.zero:new Vector4(draft.x-12,draft.y-8,Width(draft),Depth(draft)));
 materials[0].SetFloat("_Valid",draft!=null&&Fits(draft)?1:0);
 }
 readonly Mesh[] art=new Mesh[Count*4+3];
 readonly Transform[,] joints=new Transform[Count,4];
 readonly int[] meal=new int[Count];
 bool menu;
 void Village(){
 ReadMeshes("WillowArt",0,15);ReadMeshes("WillowExtra",12,48);
 VillageHouses();
 }
 void ReadMeshes(string file,int offset,int length){
 using var reader=new System.IO.BinaryReader(new System.IO.MemoryStream(Resources.Load<TextAsset>(file).bytes));
 for(int k=0;k<length;k++){
 int n=reader.ReadInt32(),count=reader.ReadInt32();
 var v=new Vector3[n];var normal=new Vector3[n];var col=new Color[n];var tex=new Vector2[n];
 for(int j=0;j<n;j++){
 v[j]=new(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
 var a=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
 normal[j]=a;col[j]=new Color(a.x,a.y,a.z);
 tex[j]=new(reader.ReadSingle(),reader.ReadSingle());
 }
 int[] tri=new int[count];for(int j=0;j<count;j++)tri[j]=reader.ReadInt32();
 var mesh=new Mesh{vertices=v,triangles=tri,hideFlags=HideFlags.HideAndDontSave};
 if(offset!=0||k<12){mesh.normals=normal;mesh.uv=tex;}else mesh.colors=col;
 art[offset==0&&k>=12?Count*4+k-12:k+offset]=mesh;
 }
 }
 readonly Mesh[] complete=new Mesh[Count];
 Mesh Whole(int i){
 var parts=new CombineInstance[4];
 for(int k=0;k<4;k++)parts[k]=new CombineInstance{mesh=art[i*4+k],transform=Matrix4x4.TRS(Vector3.zero,Quaternion.Euler(90,0,0),Vector3.one*.01f)};
 var mesh=new Mesh{hideFlags=HideFlags.HideAndDontSave};
 mesh.CombineMeshes(parts);complete[i]=mesh;return mesh;
 }
 void VillageHouses(){
 for(int j=0;j<4;j++){
 float x=14+j*4.55f,z=Road(x)+3.9f;
 var p=new Vector3(x,0,z);
 var g=Node("Orchard Lane",art[Count*4+j%3],materials[0]).transform;
 g.localPosition=p;g.localRotation=Quaternion.Euler(0,180+(j%2==0?12:-14),0);
 Oval(p+new Vector3(-.64f,.022f,-.1f),2.24f,1.31f,C("655840"));
 for(int a=0;a<6;a++)Oval(p+new Vector3(Rand(-.22f,.22f),.03f,-1.72f-a*.43f),Rand(.38f,.62f),.25f,Mix(C("c79677"),C("efd6a6")));
 Tree(x+2.22f,z+.6f,3.7f,true);
 for(int a=0;a<24;a++){
 var q=p+new Vector3((a%2==0?1:-1)*Rand(1.12f,2.12f),.22f,Rand(-2,-1));
 Ball(q,.39f,.37f,Mix(C("4a7146"),C("a6b451")),.08f);
 Ball(q+Vector3.up*.36f,.08f,.075f,C(a%3==0?"ff9661":"fff2bc"),.09f);
 }
 }
 }
 void Meals(){
 for(int i=0;i<Count;i++){
 for(int k=0;k<4;k++)joints[i,k]=Node("Dining joint",art[4*i+k],materials[1+i]).transform;
 }
 for(int j=0;j<3;j++){
 if(j==1){
 for(int k=-4;k<=4;k++)Ball(new Vector3(k*.04f,k*k*.007f,0),.062f,.072f,C("ffcf31"));
 Shape();continue;}
 if(j==2){
 Ball(Vector3.zero,.135f,.169f,C("efa52a"));
 for(int k=-1;k<=1;k++)Log(Vector3.up*.12f,new Vector3(.09f*k,.25f-.04f*Abs(k),0),.038f,C("659a39"));
 Shape();continue;}
 var c=C(j==0?"e33126":"ffd250");
 Ball(Vector3.zero,.145f,.135f,c,0,16);
 Ball(Vector3.up*.085f,j==0?.126f:.089f,j==0?.064f:.119f,c,0,12);
 Log(Vector3.up*.115f,new Vector3(.026f,.215f,0),.014f,C("603525"));
 Ball(new Vector3(.076f,.19f,0),.065f,.026f,C("66973c"));
 Ball(new Vector3(-.056f,.066f,.116f),.025f,.034f,C("ffe8ad"));
 Shape();
 }
 }
 void Dine(int i,bool eat,float t,Vector3 p){
 pets[i].gameObject.SetActive(!eat);
 for(int j=0;j<4;j++)joints[i,j].gameObject.SetActive(eat);
 if(!eat)return;
 float phase=(5+t-until[i])*PI*1.6f;
 float bite=Pow(.5f-.5f*Cos(phase),2);
 bool playing=Paired(i);
 var facing=playing?Quaternion.Euler(0,heading[i],0):Quaternion.Euler(-17,180,0);
 var fruit=new Vector3(0,.305f+.115f*bite,.37f+.027f*Sin(phase));
 if(playing)fruit=new Vector3(0,.37f,.36f);
 var center=p+Vector3.up*.055f;
 for(int j=0;j<4;j++){
 var g=joints[i,j];float side=j==2?-1:1;
 Vector3 pivot=j==0?Vector3.zero:j==1?Vector3.up*.42f:new Vector3(side*.207f,.268f,.065f);
 Vector3 dest=j<2?pivot:new Vector3(side*.157f,fruit.y-.012f,fruit.z-.124f);
 var rot=j==0?Quaternion.identity:j==1?Quaternion.Euler(8*bite,0,3*Sin(phase)):Quaternion.Euler(-74,side*-22,0);
 g.localScale=Vector3.one*1.45f;
 g.localRotation=facing*rot;
 g.localPosition=center+facing*(dest-rot*pivot)*1.45f;
 }
 if(playing)return;
 var food=bowls[i];food.GetComponent<MeshFilter>().sharedMesh=shapes[5+meal[i]];
 food.localPosition=center+facing*fruit*1.45f;
 food.localRotation=facing*Quaternion.Euler(0,0,8*Sin(phase));
 food.localScale=Vector3.one*(1.42f-.08f*Floor(phase/(2*PI)));
 }
}
