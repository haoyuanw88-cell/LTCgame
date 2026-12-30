using System.Linq;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public sealed class LTCRadarGraphic : MaskableGraphic
{
    float[] values;

    protected override void Awake()
    {
        base.Awake();
        useLegacyMeshGeneration=false;
    }

    public void SetValues(float[] fractions)
    {
        values=fractions;
        SetAllDirty();
    }
    public static Vector2 Direction(int i)
    {
        float a=i*Mathf.PI/3;
        return new Vector2(Mathf.Sin(a),Mathf.Cos(a));
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if(values==null || values.Length!=6) return;
        var rect=rectTransform.rect;
        var center=rect.center;
        float radius=Mathf.Min(rect.width,rect.height)*.40f;
        Vector2 Point(int i,float fraction)=>center+Direction(i)*radius*fraction;
        void Triangle(Vector2 a,Vector2 b,Vector2 c,Color32 tint)
        {
            int start=mesh.currentVertCount;
            mesh.AddVert(a,tint,Vector2.zero);
            mesh.AddVert(b,tint,Vector2.zero);
            mesh.AddVert(c,tint,Vector2.zero);
            mesh.AddTriangle(start,start+1,start+2);
        }
        void Line(Vector2 a,Vector2 b,float width,Color32 tint)
        {
            if(a==b) return;
            var offset=Vector2.Perpendicular(b-a).normalized*radius*width/2;
            Triangle(a+offset,b+offset,b-offset,tint);
            Triangle(a+offset,b-offset,a-offset,tint);
        }
        var grid=new Color32(146,112,79,155);
        var ink=new Color32(93,59,37,255);
        var coral=new Color32(179,61,43,255);
        bool full=values.All(v=>!float.IsNaN(v));
        for(int i=0;i<6;i++)
            Triangle(center,Point(i,1),Point((i+1)%6,1),new Color32(255,250,230,255));
        for(int i=0;i<6;i++)
        {
            int j=(i+1)%6;
            if(full) Triangle(center,Point(i,values[i]),Point(j,values[j]),new Color32(244,113,87,145));
        }
        for(int i=0;i<6;i++)
        {
            int j=(i+1)%6;
            Line(center,Point(i,1),.014f,ink);
            for(int k=1;k<4;k++) Line(Point(i,k/4f),Point(j,k/4f),.009f,grid);
            Line(Point(i,1),Point(j,1),.032f,ink);
        }
        for(int i=0;i<6;i++)
        {
            if(float.IsNaN(values[i])) continue;
            int j=(i+1)%6;
            var p=Point(i,values[i]);
            Line(p,full ? Point(j,values[j]) : center,.017f,coral);
        }
        for(int i=0;i<6;i++)
        {
            if(float.IsNaN(values[i])) continue;
            var p=Point(i,values[i]);
            for(int k=0;k<6;k++)
            {
                var a=Direction(k)*radius;
                var b=Direction(k+1)*radius;
                Triangle(p,p+a*.046f,p+b*.046f,ink);
                Triangle(p,p+a*.031f,p+b*.031f,new Color32(255,197,87,255));
            }
        }
    }
}
