using System;
using System.Linq;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.TestTools;
public class MeadowPlayTests {
 [UnityTest] public IEnumerator SixRecaps(){
  var type=Type.GetType("MeadowUI, Assembly-CSharp",true);
  for(int i=0;i<6;i++){
   var values=new[]{"答對　25 題|本次答對的題數","錯誤　1 次|選錯的次數，請和速度一起看。","正確率　96.2%|已答題中的正確比例。","相同題平均　1.72 秒|相同題的平均作答時間。","不同題平均　2.79 秒|不同題的平均作答時間。","平均時間差　1.06 秒|不同題平均減相同題平均。"};
   var sample=Activator.CreateInstance(type.GetMethod("Result").GetParameters()[2].ParameterType);
   type.GetMethod("Result").Invoke(null,new object[]{i,"245 分　金幣 +37",sample,0,values});
   yield return null;
   var root=GameObject.Find("MeadowResult");Assert.NotNull(root);
   try{
    if(i==0){yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Application.temporaryCachePath+"/Finish.png");yield return null;}
    foreach(var a in root.GetComponentsInChildren<RawImage>())Assert.NotNull(a.texture);
    root.GetComponentsInChildren<Button>().First(b=>b.name.StartsWith("查看表現")).onClick.Invoke();
    yield return null;
    var detail=root.transform.Find("Details");Assert.NotNull(detail);
    if(i==0){yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Application.temporaryCachePath+"/MeadowDetail2.png");yield return null;
     detail.GetComponentsInChildren<Button>().First(b=>b.name.StartsWith("任務指數")).onClick.Invoke();}
    detail.GetComponentsInChildren<Button>().First(b=>b.name.StartsWith("錯誤")).onClick.Invoke();
    Canvas.ForceUpdateCanvases();
    Assert.IsTrue(detail.GetComponentsInChildren<Text>().Any(t=>t.text.StartsWith("選錯的次數")));
    foreach(var t in detail.GetComponentsInChildren<Text>()){Assert.NotNull(t.font);Assert.Greater(t.rectTransform.rect.width,0);}
    if(i==0){yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Application.temporaryCachePath+"/MeadowDetail.png");}
    detail.GetComponentsInChildren<Button>().First(b=>b.name.Contains("返回結算")).onClick.Invoke();
    yield return null;Assert.IsFalse(detail);
   }finally{UnityEngine.Object.Destroy(root);}
   yield return null;
  }
 }
}
