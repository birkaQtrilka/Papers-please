using UnityEditor;
using UnityEngine;

public static class PaperGridMeshCreator
{
    [MenuItem("Tools/Create Paper Grid Mesh")]
    static void Create()
    {
        const int n = 32; // quads per side
        int vc = (n + 1) * (n + 1);
        var verts = new Vector3[vc];
        var normals = new Vector3[vc];
        var uvs = new Vector2[vc];
        var tris = new int[n * n * 6];

        for (int y = 0; y <= n; y++)
            for (int x = 0; x <= n; x++)
            {
                int i = y * (n + 1) + x;
                float u = x / (float)n, v = y / (float)n;
                verts[i] = new Vector3(u - 0.5f, v - 0.5f, 0f); // 1x1, centered pivot, XY plane
                normals[i] = Vector3.back;                       // same as Unity's Quad (-Z)
                uvs[i] = new Vector2(u, v);
            }

        int t = 0;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int i = y * (n + 1) + x;
                // Same winding as Unity's built-in Quad
                tris[t++] = i; tris[t++] = i + n + 1; tris[t++] = i + 1;
                tris[t++] = i + n + 1; tris[t++] = i + n + 2; tris[t++] = i + 1;
            }

        var mesh = new Mesh { name = "PaperGrid" };
        mesh.vertices = verts;
        mesh.normals = normals;
        mesh.uv = uvs;
        mesh.triangles = tris;
        // The shader moves vertices, so give the bounds some volume
        // to avoid culling when the paper is viewed edge-on.
        mesh.bounds = new Bounds(Vector3.zero, new Vector3(1f, 1f, 0.5f));

        AssetDatabase.CreateAsset(mesh, "Assets/Models/MyModels/PaperGrid.asset");
        AssetDatabase.SaveAssets();
        Debug.Log("Created Assets/Models/MyModels/PaperGrid.asset");
    }
}