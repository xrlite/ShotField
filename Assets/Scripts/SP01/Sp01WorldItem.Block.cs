using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01WorldItem
    {
        static readonly Mesh[] blocks = new Mesh[3];
        bool UseBlock(string source, int level)
        {
            if (!variants.ContainsKey(source))
            {
                var view = new GameObject("Block").transform;
                view.SetParent(transform,false);
                view.localPosition = Vector3.up*.06f;
                if (!blocks[level]) blocks[level] = MakeBlock(level*.12f);
                view.gameObject.AddComponent<MeshFilter>().sharedMesh = blocks[level];
                var prefab = Resources.Load<GameObject>("UI/ModelBlockF9E6BC");
                view.gameObject.AddComponent<MeshRenderer>().sharedMaterial = prefab.GetComponent<Renderer>().sharedMaterial;
                view.gameObject.AddComponent<BoxCollider>().size = Vector3.one*.12f;
                Sp01DeviceMesh.Attach(view.gameObject);
                variants.Add(source,view);
            }
            Activate(source);
            return true;
        }

        // Six faces, twelve chamfers and eight corner triangles.
        static Mesh MakeBlock(float bevel)
        {
            var verts = new List<Vector3>();
            var indices = new List<int>();
            float h = .5f - bevel;
            var axes = new[] { Vector3.right, Vector3.up, Vector3.forward };
            void Face(params Vector3[] points)
            {
                int start = verts.Count;
                foreach (var p in points) verts.Add(.12f*p);
                bool flip = Vector3.Dot(Vector3.Cross(points[1]-points[0],points[2]-points[0]),points[0]) < 0;
                for (int j=2; j<points.Length; j++)
                {
                    indices.Add(start);
                    indices.Add(start + (flip ? j : j-1));
                    indices.Add(start + (flip ? j-1 : j));
                }
            }
            for (int i=0; i<3; i++)
            {
                var a=axes[i]; var b=axes[(i+1)%3]; var c=axes[(i+2)%3];
                for (int s=-1; s<=1; s+=2)
                {
                    var p=.5f*s*a;
                    Face(p+h*(b+c),p+h*(b-c),p-h*(b+c),p-h*(b-c));
                    if (bevel==0) continue;
                    for (int k=-1; k<=1; k+=2)
                    {
                        var u=p+h*k*b;
                        var v=h*s*a+.5f*k*b;
                        Face(u+h*c,u-h*c,v-h*c,v+h*c);
                        if (i!=0) continue;
                        for (int t=-1; t<=1; t+=2)
                            Face(u+h*t*c,v+h*t*c,h*(s*a+k*b)+.5f*t*c);
                    }
                }
            }
            var mesh = new Mesh { name="ShotFieldBlock" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
