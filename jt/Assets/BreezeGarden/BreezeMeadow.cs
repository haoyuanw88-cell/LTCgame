using UnityEngine;
using System.Collections.Generic;
using R=UnityEngine.Random;
using static UnityEngine.Mathf;

[ExecuteAlways]
public partial class BreezeMeadow:MonoBehaviour{
 public Shader brush;
 public GameObject[] models;
 public Texture[] coats;
 public Camera eye;
 public float windSpeed=1;
 [Range(0,1)] public float dusk;
 public bool live=true;
 readonly List<Vector3> points=new();
 readonly List<int> faces=new();
 readonly List<Color> colors=new();
 readonly List<Vector2> uv=new();
 readonly List<Material> materials=new();
 readonly List<GameObject> spawned=new();
 readonly Transform[] pets=new Transform[Count], shadows=new Transform[Count], leaves=new Transform[45];
 Mesh land,disc,leaf;
 float clock,stamp;
 static float Rand(float lo,float hi)=>R.Range(lo,hi);
 static Color C(string s){ColorUtility.TryParseHtmlString("#"+s,out var c);return QualitySettings.activeColorSpace==ColorSpace.Linear?c.linear:c;}
 static Color Mix(Color a,Color b)=>Color.Lerp(a,b,R.value);
 GameObject Node(string title,Mesh m,Material mat){
 var g=new GameObject(title){hideFlags=HideFlags.HideAndDontSave};
 g.transform.SetParent(transform,false);
 g.AddComponent<MeshFilter>().sharedMesh=m;g.AddComponent<MeshRenderer>().sharedMaterial=mat;
 spawned.Add(g);return g;
 }
 Material Paint(Texture tex=null){
 var mat=new Material(brush){hideFlags=HideFlags.HideAndDontSave};
 if(tex){mat.mainTexture=tex;mat.SetFloat("_Pet",1);}
 materials.Add(mat);return mat;
 }
 int V(Vector3 p,Color c,float f=0,float mode=0){
 points.Add(p);colors.Add(c);uv.Add(new Vector2(f,mode));return points.Count-1;
 }
 void Tri(int a,int b,int c){faces.Add(a);faces.Add(b);faces.Add(c);}
 Mesh Finish(){
 var m=new Mesh{indexFormat=UnityEngine.Rendering.IndexFormat.UInt32,hideFlags=HideFlags.HideAndDontSave};
 m.SetVertices(points);m.SetColors(colors);m.SetUVs(0,uv);m.SetTriangles(faces,0);
 points.Clear();colors.Clear();faces.Clear();uv.Clear();return m;
 }
 void Oval(Vector3 p,float x,float z,Color c,float f=0,int count=12){
 int a=V(p,c,f);
 for(int i=0;i<count;i++){
 float u=i*6.283185f/count;
 V(p+new Vector3(Cos(u)*x,0,Sin(u)*z),c,f);
 Tri(a,a+1+i,a+1+(i+1)%count);}
 }
 void Ball(Vector3 p,float r,float h,Color c,float flex=0,int sides=7){
 int a=points.Count;
 for(int j=0;j<=4;j++){
 float t=(j-2)*PI/4;
 for(int i=0;i<sides;i++){
 float u=i*PI*2/sides+.34f*j;
 var dir=new Vector3(Cos(t)*Cos(u),Sin(t),Cos(t)*Sin(u));
 float l=Clamp01(.58f+Vector3.Dot(dir,new Vector3(.46f,.55f,-.15f)));
 var col=Color.Lerp(c*new Color(.39f,.48f,.61f),c*new Color(1.25f,1.16f,.86f),l);
 V(p+Vector3.Scale(dir,new Vector3(r,h,r)),col,flex*(1+.25f*dir.y));
 int b=a+j*sides+i,d=a+j*sides+(i+1)%sides;
 if(j>0){Tri(b-sides,d-sides,b);Tri(d-sides,d,b);}
 }}
 }
 void Log(Vector3 a,Vector3 b,float r,Color c){
 Vector3 u=Vector3.Cross((b-a).normalized,Vector3.forward);
 if(u.magnitude<.1f)u=Vector3.right;u.Normalize();
 Vector3 v=Vector3.Cross(u,(b-a).normalized);int start=points.Count;
 for(int i=0;i<8;i++){
 Vector3 d=u*Cos(i*PI/4)+v*Sin(i*PI/4);
 Color tint=c*(.8f+.28f*d.x+.22f*d.y);
 V(a+r*d,tint);V(b+r*d,tint);
 int j=start+i*2,k=start+(i+1)%8*2;
 Tri(j,k,j+1);Tri(j+1,k,k+1);}
 Ball(b,r,r*.55f,c);
 }
 float Edge(float x)=>-9.6f+1.4f*Cos(x*.38f)+.38f*Sin(x*.76f);
 Color Shade(float x,float z){
 float sun=PerlinNoise(x*.19f+30,z*.28f+50)*.75f+.25f*PerlinNoise(x*2+10,z*2+18);
 return Color.Lerp(C("547950"),C("cdd86c"),Clamp01(sun*1.8f-.36f));}
 void Tree(float x,float z,float h,bool pine){
 Vector3 p=new(x,0,z);
 Oval(p+new Vector3(-.64f,.014f,-.11f),1.28f,.55f,C("63784b"));
 Log(p,p+Vector3.up*h*.66f,.136f,C("8a5747"));
 var dark=Mix(C("324e55"),C("486950"));var light=Mix(C("aacc58"),C("edd468"));
 if(!pine)for(int s=-1;s<=1;s+=2)Log(p+Vector3.up*.77f,p+new Vector3(s*.64f,h*.56f,0),.08f,C("82523b"));
 for(int j=0;j<(pine?80:86);j++){
 float t=Rand(-1,1),a=Rand(0,6.28f);
 float radius=(pine?.49f*(1-t):1.08f*Sqrt(1-t*t))*Rand(.56f,1);
 Vector3 q=new(Cos(a)*radius,h*(.69f+t*.29f),Sin(a)*radius);
 float r=Rand(.23f,.49f)*(pine?.84f:1);
 var tint=Color.Lerp(dark,light,Clamp01(.45f+t*.42f+q.x*.64f+Rand(-.15f,.15f)));
 Ball(p+q,r,r*(pine?1.55f:.82f),tint,.17f+.08f*t,6);
 for(int k=0;k<15;k++){
 Vector3 b=p+q+R.onUnitSphere*r;
 float f=.17f+.08f*t;
 Color ink=tint*Rand(.81f,1.23f);
 var v=new Vector3(Rand(-.17f,.17f),Rand(.07f,.19f),-.06f);
 var w=new Vector3(.063f,-v.x*.42f,0);
 int n=V(b-v,ink,f);V(b-w,ink,f);V(b+v,ink,f+.04f);V(b+w,ink,f);
 Tri(n,n+1,n+2);Tri(n,n+2,n+3);
 }
 }}
 void Build(){
 var paint=Paint();
 Oval(Vector3.zero,.43f,.26f,C("857c48"));disc=Finish();
 Ball(Vector3.zero,.062f,.014f,C("ffe693"),0,5);leaf=Finish();
 const int size=344;
 for(int j=0;j<=size;j++)for(int i=0;i<=size;i++){
 float x=(i-125)*.19f,z=(j-172)*.13f,d=z-Edge(x);
 int a=V(new Vector3(x,0,z),d< -3.2f?Shade(x,z):d<-.28f?C("738b9b"):d<.12f?C("d3b686"):Color.Lerp(Shade(x,z),C("eac483"),SmoothStep(0,1,(x-5)/5)*SmoothStep(0,1,(1.98f-Abs(z-Road(x))+.56f*(PerlinNoise(x*1.6f,z*2)-.5f))/1.32f)),0,d<-.28f&&d> -3.2f?1:0);
 if(i*j>0){Tri(a,a-1,a-size-1);Tri(a-1,a-size-2,a-size-1);}
 }
 for(int i=0;i<23500;i++){
 float x=Rand(-18,32),z=Rand(-15,14);
 if(x>8&&Abs(z-Road(x))<1.4f||z<Edge(x)+.14f&&z>Edge(x)-3.4f)continue;
 float verge=Clamp01((Abs(x)*.55f+Abs(z)-8.3f)*.45f+PerlinNoise(20+x,30+z)-.35f);
 if(R.value>verge+.039f)continue;
 float h=Rand(.08f,.29f)*(verge+.32f);
 var p=new Vector3(x,.006f,z);
 Color c=Shade(x,z);
 for(int j=-1;j<=1;j++){
 int a=V(p+Vector3.left*h*.23f,c*.56f);
 V(p+Vector3.right*h*.23f,c*.72f);
 var mid=p+new Vector3(j*h*.22f,h*.54f,0);
 V(mid-Vector3.right*h*.13f,c*.74f,h*.13f);
 V(mid+Vector3.right*h*.13f,c*.91f,h*.13f);
 V(p+new Vector3(j*h*.62f,h*Rand(.8f,1.28f),h*.12f),Mix(c,C("bad16a")),h*.74f);
 Tri(a,a+1,a+2);Tri(a+1,a+3,a+2);Tri(a+2,a+3,a+4);}
 if(R.value<.046f)Ball(p+Vector3.up*h,.043f,.045f,Mix(C("fffbe1"),R.value>.5f?C("ff955c"):C("fff9cb")),h*.6f,5);
 }
 Village();
 for(int i=0;i<31;i++)Tree(-18+i*1.65f,Rand(9,12),Rand(3,5),i%4!=0);
 for(int i=0;i<9;i++)Tree(-14,7-i*1.8f,4,i%3!=0);
 for(int i=0;i<6;i++)Tree(12+i*3,-6.8f,3,true);
  for(int i=0;i<140;i++){
 float x=Rand(-16,30),z=Rand(-11,12);
 if(z<Edge(x)||z<8.5f&&z>-8.4f)continue;
 float r=Rand(.22f,.68f);Ball(new Vector3(x,.17f,z),r,r*.8f,Mix(C("406155"),C("adbd58")),.135f);
 }
 for(int i=0;i<54;i++){
 float x=Rand(-9,9),z=Rand(-7,6);
 if(z<Edge(x)+.7f)continue;
 for(int k=0;k<5;k++)Oval(new Vector3(x+Rand(-.42f,.42f),.025f,z+Rand(-.28f,.28f)),.033f,.033f,C("fff9cc")*1.6f);
 }
  for(int i=0;i<9;i++){
 var p=new Vector3(i*.83f-1,.04f,8.45f+.17f*Sin(i));
 Log(p,p+Vector3.up*.69f,.078f,C("986040"));
 if(i<8)for(float y=.24f;y<.65f;y+=.31f)Log(p+Vector3.up*y,p+new Vector3(.83f,y,.17f*(Sin(i+1)-Sin(i))),.044f,C("bb7951"));
 }
 land=Finish();Node("Willow bank",land,paint);
 for(int i=0;i<leaves.Length;i++)leaves[i]=Node("Sun mote",leaf,paint).transform;
 for(int i=0;i<Count;i++){
 var src=i<3?models[i].GetComponentInChildren<MeshFilter>().sharedMesh:Whole(i);
 pets[i]=Node(ids[i],src,Paint(coats[i%3])).transform;
 shadows[i]=Node("Contact",disc,paint).transform;
 }
 }
 void OnEnable(){
 if(!brush||models==null||models.Length<3||!models[0])return;
 var state=R.state;R.InitState(287);
 try{eye.orthographicSize=5.65f;ResetWalk();Build();Props();InitPlay();Sample(0);}finally{R.state=state;}
 }
 readonly Vector3[] walk=new Vector3[Count];
 readonly float[] heading=new float[Count],goal=new float[Count],timer=new float[Count];
 System.Random rng;
 float last;
 void Move(float dt){
 for(int i=0;i<Count;i++){
 if(!Owned(i)||grid||Frozen(i)||held==i||act[i]!=0)continue;
 if((timer[i]-=dt)<=0){
 goal[i]=heading[i]+(float)rng.NextDouble()*170-85;
 timer[i]=1+(float)rng.NextDouble()*3;
 }
 float turn=MoveTowardsAngle(heading[i],goal[i],dt*112);
 for(int j=0;j<24;j++){
 float angle=turn+(j%2==0?1:-1)*15*((j+1)/2);
 Vector3 dir=Quaternion.Euler(0,angle,0)*Vector3.forward;
 var q=walk[i]+dir*.6f;
 if(!Open(q,i))continue;
 bool blocked=false;
 for(int k=0;k<Count;k++)if(k!=i&&Owned(k)){
 var gap=walk[k]-walk[i];
 if(gap.sqrMagnitude<2.9f&&Vector3.Dot(gap,dir)>0)blocked=true;
 }
 if(blocked)continue;
 if(j>0){goal[i]=angle;timer[i]=1.2f;}
 heading[i]=angle;walk[i]+=dir*dt*(.86f+(i%3)*.115f);break;
 }
 }}
 void ResetWalk(){
 rng=new System.Random(7281);last=0;
 walk[0]=new(-2,0,-1);walk[1]=new(2,0,1);walk[2]=new(0,0,2);
 for(int i=0;i<Count;i++){if(i>=3)walk[i]=new Vector3((i%6-2.5f)*2,0,i<9?-3.5f:3.8f);
 goal[i]=heading[i]=125+i*44;timer[i]=i+1;nextAct[i]=9+i*3;demo[i]=.5f;}
 }
 public void Sample(float t){
 if(rng==null||t<last)ResetWalk();
 float dt=Min(.25f,t-last);last=t;
 TimeStep=dt;Toss(t);
 while(dt>0){Move(Min(dt,.02f));dt-=.02f;}
 foreach(var mat in materials){
 mat.SetFloat("_Clock",t*windSpeed);
 mat.SetFloat("_Dusk",dusk);
 for(int k=0;k<3;k++)mat.SetVector("_Friend"+k,Owned(k)?walk[k]:Vector3.one*1000);
 }
 for(int i=0;i<Count;i++){
 if(!Owned(i)){Hide(i);continue;}
 shadows[i].gameObject.SetActive(true);
 float u=t*(5+i%3*.51f)+i;
 var pos=walk[i]+Vector3.up*.018f;
 shadows[i].localPosition=pos;
 Pose(i,t,u,pos);
 }
 for(int i=0;i<leaves.Length;i++){
 float u=t+i*711.22f;
 leaves[i].localPosition=new Vector3(Repeat(u*.86f,16)-8,1+.78f*Sin(u*1.35f),4*Sin(i*89f)+.22f*Sin(u));
 leaves[i].localRotation=Quaternion.Euler(u*60,u*30,30);
 leaves[i].localScale=new Vector3(.87f,.54f,.42f);
 }
 }
 void Update(){
 if(!live||!pets[0])return;
 clock+=Application.isPlaying?Time.deltaTime:Min(.05f,Max(0,Time.realtimeSinceStartup-stamp));
 stamp=Time.realtimeSinceStartup;
 if(Application.isPlaying)InputFrame();
 Sample(clock);
 }
 void OnDisable(){
 foreach(var g in spawned)if(g)DestroyImmediate(g);
 foreach(var m in materials)if(m)DestroyImmediate(m);
 foreach(var mesh in complete)if(mesh)DestroyImmediate(mesh);
 foreach(var mesh in art)if(mesh)DestroyImmediate(mesh);
 foreach(var mesh in shapes)DestroyImmediate(mesh);shapes.Clear();decor.Clear();
 spawned.Clear();materials.Clear();
 if(leaf)DestroyImmediate(leaf);if(land)DestroyImmediate(land);if(disc)DestroyImmediate(disc);
 }
}
