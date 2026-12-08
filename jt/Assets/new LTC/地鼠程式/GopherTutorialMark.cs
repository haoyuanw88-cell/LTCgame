using UnityEngine;
using UnityEngine.UI;

/// <summary>Resolution-independent check/cross strokes, without font glyph dependencies.</summary>
public sealed class GopherTutorialMark : MaskableGraphic
{
    public bool isCheck;

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var rect = GetPixelAdjustedRect();
        float size = Mathf.Min(rect.width, rect.height);
        Vector2 center = rect.center;
        if (isCheck)
        {
            Stroke(mesh, center + new Vector2(-.38f, -.01f) * size,
                center + new Vector2(-.10f, -.30f) * size, size * .14f);
            Stroke(mesh, center + new Vector2(-.10f, -.30f) * size,
                center + new Vector2(.40f, .34f) * size, size * .14f);
        }
        else
        {
            Stroke(mesh, center + new Vector2(-.32f, -.32f) * size,
                center + new Vector2(.32f, .32f) * size, size * .14f);
            Stroke(mesh, center + new Vector2(-.32f, .32f) * size,
                center + new Vector2(.32f, -.32f) * size, size * .14f);
        }
    }

    void Stroke(VertexHelper mesh, Vector2 start, Vector2 end, float thickness)
    {
        var direction = (end - start).normalized;
        var normal = new Vector2(-direction.y, direction.x) * thickness * .5f;
        int index = mesh.currentVertCount;
        mesh.AddVert(start - normal, color, Vector2.zero);
        mesh.AddVert(start + normal, color, Vector2.zero);
        mesh.AddVert(end + normal, color, Vector2.zero);
        mesh.AddVert(end - normal, color, Vector2.zero);
        mesh.AddTriangle(index, index + 1, index + 2);
        mesh.AddTriangle(index, index + 2, index + 3);
    }
}
