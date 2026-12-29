using UnityEngine;
using UnityEngine.UI;

// Draw only the medal silhouette. Atlas positions are measured from the top left.
public sealed class MeadowMedal : RawImage
{
    public int rank;
    static readonly Vector2[] Centres = {
        new Vector2(1038,371), new Vector2(1038,483), new Vector2(1038,603)
    };

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (rank < 1 || rank > 3) return;
        var centre = Centres[rank-1];
        var rect = rectTransform.rect;
        float scale = Mathf.Min(rect.width/64f, rect.height/75f);
        void Vertex(float x, float y, float opacity=1f)
        {
            var pos = rect.center + new Vector2(x,6.5f-y)*scale;
            var uv = new Vector2((centre.x+x)/1577f,1f-(centre.y+y)/874f);
            var tint = color;
            tint.a *= opacity;
            mesh.AddVert(pos,tint,uv);
        }
        Vertex(0,0);
        // Both ribbons are part of the same outline, leaving the notch transparent.
        for(int i=0;i<=64;i++)
        {
            float angle = Mathf.Lerp(2.31f, 2*Mathf.PI+.83f, i/64f);
            Vertex(30.7f*Mathf.Cos(angle),28.6f*Mathf.Sin(angle));
        }
        Vertex(26,34); Vertex(25,36); Vertex(16,37); Vertex(11,43);
        Vertex(9,43); Vertex(0,29); Vertex(-9,43); Vertex(-11,43);
        Vertex(-16,37); Vertex(-25,36); Vertex(-26,34);
        int last=mesh.currentVertCount-1;
        for(int i=1;i<=last;i++) mesh.AddTriangle(0,i==last?1:i+1,i);
    }
}
