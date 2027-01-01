using UnityEngine;
using LTC.Identity;
using static UnityEngine.Mathf;

public partial class BreezeMeadow {
 const int Count=15;
 readonly string[] ids={"rabbit","deer","shiba","cat","dog","penguin","chick","turtle","hamster","snow_ferret","fox","panda","sheep","raccoon","dragon"}, foods={"F_APPLE","F_BANANA","F_PINE"};
 readonly float[] demo=new float[Count];
 int pressed=-1,page,ballIndex=-1,first,second;
 float began,again,noticeEnd;
 bool book,ring,busy;
 string notice="";
 Vector3 homeBall,left,right;
 bool Paired(int i)=>ballIndex>=0&&(first==i||second==i);
 bool Frozen(int i)=>Paired(i)||pressed==i;
 void RestoreBall(){
 if(ballIndex>=0&&ballIndex<decor.Count){
 var tr=decor[ballIndex].transform;tr.localPosition=homeBall;tr.localScale=Vector3.one;
 }
 ballIndex=-1;again=clock+9;
 }
 void Toss(float t){
 if(grid||catalogue||book||held>=0||ring||pressed>=0){if(ballIndex>=0)RestoreBall();return;}
 if(ballIndex<0){
 if(t<again)return;
 again=t+3;
 for(int n=0;n<layout.items.Count;n++){
 var f=layout.items[n];if(f.itemCode!="G_BALL")continue;
 homeBall=Cell(f.x,f.y);
 for(int j=0;j<Count;j++){
 if(!Owned(j)||act[j]!=0)continue;
 for(int k=0;k<Count;k++){
 if(!Owned(k)||k==j||act[k]!=0)continue;
 Vector3 axis=(walk[k]-homeBall).normalized;
 if(axis.sqrMagnitude<.1f)continue;
 left=homeBall-axis*1.08f;right=homeBall+axis*1.78f;
 if(!Open(left,j)||!Open(right,k))continue;
 bool clear=true;
 for(int a=1;a<=20;a++){
 float u=a*.05f;
 var l=Vector3.Lerp(walk[j],left,u);var r=Vector3.Lerp(walk[k],right,u);
 if((l-r).sqrMagnitude<1.2f){clear=false;break;}
 foreach(var other in layout.items){
 var o=Cell(other.x,other.y);
 if((l-o).sqrMagnitude<.69f||(r-o).sqrMagnitude<.69f)clear=false;
 }}
 if(!clear)continue;
 first=j;second=k;ballIndex=n;began=-1;return;
 }}}
 return;
 }
 var tr=decor[ballIndex].transform;
 if(began<0){
 foreach(int i in new[]{first,second}){
 var dest=i==first?left:right;
 var diff=dest-walk[i];
 if(diff.sqrMagnitude>.001f)heading[i]=Atan2(diff.x,diff.z)*Rad2Deg;
 walk[i]=Vector3.MoveTowards(walk[i],dest,1.9f*TimeStep);
 }
 if(walk[first]==left&&walk[second]==right)began=t;
 return;
 }
 float elapsed=t-began;
 var dir=(right-left).normalized;
 heading[first]=Atan2(dir.x,dir.z)*Rad2Deg;heading[second]=heading[first]+180;
 var a1=left+dir*.51f+Vector3.up*.56f;
 var b1=right-dir*.51f+Vector3.up*.56f;
 var rest=homeBall+Vector3.up*.34f;
 float phase=Clamp(elapsed-.6f,0,6);
 float u1=SmoothStep(0,1,Clamp01((Repeat(phase,1.5f)-.44f)/1.06f));
 if(Repeat(phase,3)>=1.5f)u1=1-u1;
 var center=Vector3.Lerp(a1,b1,u1)+Vector3.up*(4.8f*u1*(1-u1));
 float lift=Clamp01(Min(elapsed,7.2f-elapsed)/.6f);
 float scale=Lerp(1,.59f,lift);
 tr.localScale=Vector3.one*scale;
 tr.localPosition=Vector3.Lerp(rest,center,lift)-Vector3.up*(.34f*scale);
 if(elapsed>=7.2f){RestoreBall();again=t+10;}
 }
 float TimeStep;
 void Notify(string s){notice=s;noticeEnd=clock+3;}
 void Feed(int i,int f){
 if(Guest||busy||!Owned(i))return;
 if(!PlayerIdentityService.Current.IsReady){
 demo[i]=Min(1,demo[i]+1f/3);Eat(i,f);Notify("試玩餵食 · 不扣庫存");return;
 }
 if(!LTCPetCollectionService.IsOwned(ids[i])){Notify("尚未擁有這隻寵物");return;}
 if(quantity[f]<1)return;
 if(PetHungerService.RemainingSeconds(ids[i])>=PetHungerService.FullSeconds-2){Notify("已吃飽了");return;}
 busy=true;StartCoroutine(FeedFresh(i,f));
 }
 public static string CheckMeal(CloudSaveSnapshot data,string petCode,string foodCode){
 if(data==null)return "存檔尚未同步";
 var pet=System.Array.Find(data.pets??System.Array.Empty<CloudPet>(),p=>p!=null&&p.itemCode==petCode);
 if(pet==null)return "寵物清單已變更";
 if(pet.food>=PetHungerService.FullSeconds-1)return "寵物已吃飽了";
 if(!System.Array.Exists(data.inventory??System.Array.Empty<CloudInventory>(),v=>v!=null&&v.itemCode==foodCode&&v.quantity>0))return "這份點心已用完";
 return null;
 }
 System.Collections.IEnumerator FeedFresh(int i,int f){
 string token=account,pet=LTCPetCollectionService.ItemCode(ids[i]),food=foods[f];
 CloudSaveSnapshot snapshot=null;string error=null;
 yield return CloudSaveClient.Read((s,e)=>{snapshot=s;error=e;});
 if(token!=account){busy=false;yield break;}
 error=error??CheckMeal(snapshot,pet,food);
 if(error!=null){busy=false;Notify(error);Sync();yield break;}
 CloudPetFeedResult result=null;
 yield return CloudSaveClient.FeedPet(LTCPetCollectionService.CreateOperationId(),pet,food,(r,e)=>{result=r;error=e;});
 busy=false;
 if(token!=account)yield break;
 if(result==null||result.petCode!=pet||result.foodCode!=food||result.foodQuantity<0){
 Notify(error??"餵食結果未確認");Sync();yield break;}
 PetHungerService.ApplyCloudPet(ids[i],result.food,result.fedAt);
 InventoryData.SetItemCount(food,result.foodQuantity);
 quantity[f]=result.foodQuantity;Eat(i,f);Notify("餵食成功");
 }
 void Eat(int i,int f){
 RestoreBall();meal[i]=f;ActionFor(i,1,clock);ring=menu=false;
 }
 Font uiFont;
 bool blockedUI;
 void OnGUI(){
 if(Guest||!Application.isPlaying||!pets[0]||!album||album.IsOpen)return;
 #if UNITY_WEBGL && !UNITY_EDITOR
 if(!uiFont)uiFont=Resources.Load<Font>("SocialArt/RecapFont");
 #else
 if(!uiFont)uiFont=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft JhengHei","Noto Sans CJK TC","Arial"},28);
 #endif
 float W=Screen.width,H=Screen.height,w=W/7,h=H*.092f;
 var style=new GUIStyle(GUI.skin.label){font=uiFont,fontSize=(int)Min(w*.165f,h*.43f),alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold};
 style.normal.textColor=CUI(61,46,36);
 if(Event.current.type==EventType.Layout)blockedUI=false;
 void Fill(Rect r,Color c,float radius){
 GUI.DrawTexture(r,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,c,0,radius);
 }
 bool Btn(Rect r,string title,bool active=false){
 bool hover=r.Contains(Event.current.mousePosition);
 if(hover)blockedUI=true;
 Fill(r,CUI(95,64,42),r.height*.46f);
 Fill(new Rect(r.x+2,r.y+2,r.width-4,r.height-5),active?CUI(191,221,120):hover?CUI(255,214,125):CUI(255,244,208),r.height*.45f);
 GUI.Label(r,title,style);return GUI.Button(r,"",GUIStyle.none);
 }
 if(saving){GUI.Label(new Rect(0,H*.8f,W,h),"正在儲存家具…",style);return;}
 if(catalogue){
 Fill(new Rect(W*.13f,H*.13f,W*.74f,H*.72f),CUI(255,248,224),32);
 GUI.Label(new Rect(0,H*.18f,W,h),"家具手冊   ·   選擇家具後拖曳到草地",style);
 for(int k=0;k<4;k++)if(Btn(new Rect(W*(.19f+.32f*(k%2)),H*(.32f+.17f*(k/2)),W*.3f,h*1.4f),new[]{"快樂球 1×1","花箱 1×1（本機）","果樹 2×2（本機）","長椅 2×1（本機）"}[k]))Choose(k);
 if(Btn(new Rect(W*.21f,H*.69f,W*.26f,h),"移動已有家具")){catalogue=false;grid=true;}
 if(Btn(new Rect(W*.54f,H*.69f,W*.23f,h),"關閉"))catalogue=false;
 return;
 }
 if(grid){
 if(Btn(new Rect(w,H-h-6,w,h),"取消"))FinishEdit(false);
 if(draft!=null){
 if(!CloudPiece(draft)&&Btn(new Rect(w*3,H-h-6,w,h),"收回"))FinishEdit(true,true);
 if(draft!=null&&Btn(new Rect(w*5,H-h-6,w,h),Fits(draft)?"確認":"位置重疊",Fits(draft)))FinishEdit(true);
 }
 return;
 }
 for(int i=0;i<Count;i++)if(Owned(i)&&act[i]==2){
 var head=eye.WorldToScreenPoint(walk[i]+Vector3.up*1.5f);
 for(int j=0;j<3;j++){
 float t=Repeat(clock*.46f+j/3f,1);
 GUI.Label(new Rect(head.x+18+38*t,H-head.y-88*t,48,48),j==0?"z":"Z",style);
 }}
 string[] labels={"返回","圖鑑","布置","找寵物","回中心","村莊","玩球"};
  for(int i=0;i<7;i++){
 if(!Btn(new Rect(i*w+3,H-h-6,w-6,h),labels[i],grid&&i==tool+1))continue;
 ring=menu=false;RestoreBall();
 if(grid){if(i==0)grid=false;else if(i==6)focus=Vector3.zero;else tool=i-1;}
 else if(i==0){if(!busy)LTC.Mobile.LTCSceneLoader.LoadScene("GameScene");}
 else if(i==1)album.Open();
 else if(i==2){if(ready&&!busy)catalogue=true;else Notify("請等候同步");}
 else if(i==3){if(!ready)Sync();for(int j=0;j<Count;j++){selected=(selected+1)%Count;if(Owned(selected)){Inspect();break;}}if(!ring)Notify("目前沒有可顯示的寵物");}
 else if(i==4){focus=Vector3.zero;zoom=6;}
 else if(i==5){focus=new Vector3(21,0,4);zoom=5.2f;}
 else {again=0;focus=Vector3.zero;zoom=7;Notify("請在球的兩側留出接球空間");}
 }
 if(ring&&!grid){
 var a=eye.WorldToScreenPoint(walk[selected]+Vector3.up*.68f);
 float x=a.x,y=H-a.y,r=H*.195f;
 bool online=PlayerIdentityService.Current.IsReady;
 float full=online?(float)(PetHungerService.RemainingSeconds(ids[selected])/PetHungerService.FullSeconds):demo[selected];
 for(int k=0;k<=60;k++){
 float u=(.84f+k*.022f)*PI;
 Fill(new Rect(x+r*Cos(u)-h*.11f,y+r*Sin(u)-h*.11f,h*.22f,h*.22f),k<full*61?CUI(125,177,59):CUI(234,210,169),h*.11f);
 }
 if(Btn(new Rect(x-w*.65f,y-r-h*.75f,w*1.3f,h),"飽食度 "+RoundToInt(full*100)+"%"))ring=menu=false;
 bool available=!online||quantity[0]+quantity[1]+quantity[2]>0;
 if(Btn(new Rect(x+r*.94f,y-h*.5f,w,h),busy?"同步中":!online?"試吃":!available?"無點心":"餵食",menu)&&available&&!busy)menu=!menu;
 if(Btn(new Rect(x-r*.94f-w,y-h*.5f,w,h),act[selected]==2?"叫醒":"睡覺")){
 ActionFor(selected,act[selected]==2?0:2,clock);ring=false;}
 if(menu)for(int k=0;k<3;k++)if((!online||quantity[k]>0)&&Btn(new Rect(x+(k-1.5f)*w,y+r,w-4,h),new[]{"蘋果","香蕉","鳳梨"}[k]+(online?" ×"+quantity[k]:"")))Feed(selected,k);
 }
 if(noticeEnd>clock)Btn(new Rect(.25f*W,6,.5f*W,h),notice);
 }
 static Color CUI(byte r,byte g,byte b)=>new Color32(r,g,b,255);
 void Inspect(){ring=true;menu=false;focus=walk[selected];zoom=3.3f;}
}
