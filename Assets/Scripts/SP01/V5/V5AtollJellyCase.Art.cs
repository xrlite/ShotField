using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01.V5
{
    public sealed partial class V5AtollJellyCase
    {
        static readonly Color kWater = new Color(.18f,.83f,.81f,.58f);
        readonly Dictionary<Color32, Material> palette = new();
        readonly Dictionary<string,Mesh> shapes = new();

        Material Paint(Color c)
        {
            Color32 key = c;
            if (palette.TryGetValue(key, out var mat)) return mat;
            mat = Resources.Load<Material>("Atoll/A" + ColorUtility.ToHtmlStringRGB(c));
            if (!mat) mat = Sp01RailGfx.BlockMaterial(c);
            else if (Application.isMobilePlatform) Sp01DeviceMaterial.EnsureAssetMapped(mat);
            palette.Add(key,mat);
            return mat;
        }

        void BuildScenery()
        {
            BuildBaseAndWater();
            BuildIslandAndProps();
            BuildBoardwalkAndVillas();
            BuildPlaneBoatAndFish();
            BuildCoralReefs();
        }

        // Mesh vertices in the prefab already include the source parts' transforms.
        // Only independent animation/interaction pivots remain live on SpatialAdapter.
        void LoadDeviceSet(Transform stage)
        {
            var asset = Resources.Load<GameObject>("Atoll/LagoonSet");
            if (!asset) throw new System.InvalidOperationException("Missing baked LagoonSet");
            m_World = Instantiate(asset, stage, false).transform;
            m_World.name = "ProjectPreview";
            m_BoardwalkRoot = m_World.Find("Boardwalk");
            m_MainPlatformRoot = m_World.Find("Walk_MainDeck");
            ConfigureBridge();
            m_WalkColliders.Add(m_World.Find("Walk_Sand").GetComponent<BoxCollider>());
            m_WalkColliders.Add(m_BoardwalkRoot.GetComponent<BoxCollider>());
            m_WalkColliders.Add(m_MainPlatformRoot.GetComponent<BoxCollider>());
            m_Water=m_World.Find("LagoonWater").gameObject.AddComponent<V5WaterSurface>();
            foreach (Transform child in m_World)
            {
                if (!child.name.StartsWith(Prefix,System.StringComparison.Ordinal)) continue;
                var piece=child.gameObject.AddComponent<Sp01Piece>();
                piece.pieceId=child.name;
                EntityCount++;
                if (child.name.StartsWith("atoll.palm.")) PalmCount++;
                var lamp=child.Find("WarmLight");
                if (lamp)
                {
                    VillaCount++;
                    AddVillaLamp(lamp.gameObject);
                    m_Windows.Add(child.Find("Window").GetComponent<MeshRenderer>());
                }
            }
            var plane=m_World.Find("atoll.plane");
            m_Life.Propeller=plane.Find("Propeller");
            m_Life.SetupPlane(plane);
            SetupBoatRoute(m_World.Find("atoll.boat"));
            Transform a=m_World.Find("FishSchoolA"), b=m_World.Find("FishSchoolB");
            m_Life.AddFishGroup(a,a.localPosition,.17f,.34f,.3f);
            m_Life.AddFishGroup(b,b.localPosition,.10f,.28f,1.4f);
            Debug.Log("[ATOLL] baked set ready, editable="+EntityCount+" walk="+m_WalkColliders.Count);
        }

        Mesh Shape(string id, Vector3[] v, int[] indices)
        {
            if (shapes.TryGetValue(id, out var cached)) return cached;
            var mesh = new Mesh { name = id, vertices = v, uv = new Vector2[v.Length], triangles = indices };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            shapes.Add(id,mesh);
            return mesh;
        }

        Transform Model(Transform parent,string label,Vector3 pos,Vector3 size,Color color,Mesh mesh)
        {
            var go = MakeHost(parent,label,pos,Quaternion.identity);
            go.transform.localScale = size;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Paint(color);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            return go.transform;
        }

        Transform VisualBox(Transform parent,string label,Vector3 pos,Vector3 size,Color color)
        {
            if (!shapes.TryGetValue("Block",out var box))
            {
                var verts = new List<Vector3>();
                var faces = new List<int>();
                foreach (var normal in new[]{Vector3.up,Vector3.down,Vector3.left,Vector3.right,Vector3.forward,Vector3.back})
                {
                    var x = normal.y == 0 ? Vector3.up : Vector3.right;
                    var y = Vector3.Cross(normal,x);
                    int j = verts.Count;
                    verts.Add((normal-x-y)*.5f); verts.Add((normal+x-y)*.5f);
                    verts.Add((normal+x+y)*.5f); verts.Add((normal-x+y)*.5f);
                    faces.AddRange(new[]{j,j+1,j+2,j,j+2,j+3});
                }
                box = Shape("Block",verts.ToArray(),faces.ToArray());
            }
            return Model(parent,label,pos,size,color,box);
        }

        Transform Frustum(Transform parent,string label,Vector3 foot,float radius,float top,float height,int count,Color tint)
        {
            float scale = top / radius;
            string key = "Taper" + count + "_" + scale.ToString("F3");
            if (!shapes.TryGetValue(key,out var mesh))
            {
                var verts = new List<Vector3>();
                var tris = new List<int>();
                Vector3 Edge(int i)
                {
                    float a = 2*Mathf.PI*i/count;
                    return new Vector3(Mathf.Sin(a),0,Mathf.Cos(a));
                }
                for (int i=0;i<count;i++)
                {
                    var a = Edge(i); var b = Edge(i+1);
                    var c = b*scale+Vector3.up; var d = a*scale+Vector3.up;
                    int j = verts.Count;
                    verts.AddRange(new[]{a,b,c,d,d,c,Vector3.up,b,a,Vector3.zero});
                    tris.AddRange(new[]{j,j+1,j+2,j,j+2,j+3,j+4,j+5,j+6,j+7,j+8,j+9});
                }
                mesh = Shape(key,verts.ToArray(),tris.ToArray());
            }
            return Model(parent,label,foot,new Vector3(radius,height,radius),tint,mesh);
        }

        Transform Disc(Transform parent,string label,Vector3 pos,float diameter,float height,Color color)
        {
            float radius = diameter*.5f;
            float taper = label == "Mound" || label == "Brain" ? .56f : label == "IslandShore" ? .86f : 1f;
            return Frustum(parent,label,pos-Vector3.up*height*.5f,radius,radius*taper,height,diameter>.45f?40:12,color);
        }

        // The outer ring reaches the four corners. Adjacent strips share edge positions.
        void LagoonBed()
        {
            Vector3 center = new Vector3(-.40f,0,-.38f);
            var corners = new[]{new Vector3(-.7f,0,.7f),new Vector3(.7f,0,.7f),
                new Vector3(.7f,0,-.7f),new Vector3(-.7f,0,-.7f)};
            var radii = new[]{0f,.094f,.16f,.219f,.267f,1f,1f};
            var levels = new[]{.008f,.009f,.012f,.016f,.018f,.018f,.006f};
            var tones = new[]{kBlueHoleDeep,kBlueHoleMid,kLagoonCyan,kMint,kWhiteSand,kWhiteSand};
            const int n = 64;
            Vector3 Point(int ring,int i)
            {
                int edge = i/16;
                var limit = Vector3.Lerp(corners[edge],corners[(edge+1)%4],(i%16)/16f);
                var dir = (limit-center).normalized;
                float wave = 1f+.05f*Mathf.Sin(5f*Mathf.Atan2(dir.x,dir.z));
                var v = ring>=5 ? limit : center + dir*radii[ring]*wave;
                v.y = levels[ring];
                return v;
            }
            for (int ring=0;ring<tones.Length;ring++)
            {
                var v = new Vector3[n*2]; var tris = new List<int>();
                for (int i=0;i<n;i++)
                {
                    v[i] = Point(ring,i); v[i+n] = Point(ring+1,i);
                    int j = (i+1)%n;
                    tris.AddRange(new[]{i,i+n,j+n});
                    if (ring>0) tris.AddRange(new[]{i,j+n,j});
                }
                string id = "BlueHole"+ring;
                Model(m_World,id,Vector3.zero,Vector3.one,tones[ring],Shape(id,v,tris.ToArray()));
            }
        }

        void PalmCrown(Transform r,int index,float height)
        {
            r.localRotation = Quaternion.Euler(0,index*137f,0);
            Vector3 p = Vector3.zero;
            for (int j=1;j<=5;j++)
            {
                float u = j*.2f;
                var q = new Vector3(.043f*u*u,(height-.016f)*u,0);
                var trunk = Frustum(r,"Bark",p,.009f-j*.00065f,.008f-j*.00065f,
                    (q-p).magnitude+.001f,7,j%2==0?kWood:kWoodDark);
                trunk.localRotation = Quaternion.FromToRotation(Vector3.up,q-p);
                p=q;
            }
            if (!shapes.TryGetValue("Frond",out var mesh))
            {
                var v = new[]{Vector3.zero,new Vector3(.048f,.014f,-.019f),new Vector3(.05f,.021f,0),
                    new Vector3(.048f,.014f,.019f),new Vector3(.102f,-.03f,0)};
                var both = new Vector3[10]; v.CopyTo(both,0); v.CopyTo(both,5);
                mesh=Shape("Frond",both,new[]{0,2,1,0,3,2,1,2,4,2,3,4,5,6,7,5,7,8,6,9,7,7,9,8});
            }
            for(int j=0;j<8;j++)
                Model(r,"Frond",p,Vector3.one*(j%2==0?1f:.82f),j%2==0?kLeaf:kLeafLight,mesh)
                    .localRotation=Quaternion.Euler(0,j*45f,j%2==0?-9:6);
            Disc(r,"Coconut",p-Vector3.up*.012f,.024f,.018f,kWoodDark);
        }

        void Roof(Transform r,float h,float width,float depth,Color tint)
        {
            VisualBox(r,"Eaves",new Vector3(0,h,0),new Vector3(width*1.1f,.009f,depth*1.12f),kWood);
            var roof=Frustum(r,"Roof",Vector3.up*(h+.004f),1f,.31f,.051f,4,tint);
            roof.localRotation=Quaternion.Euler(0,45f,0);
            roof.localScale=new Vector3(width*.8f,.051f,depth*.8f);
            VisualBox(r,"Ridge",Vector3.up*(h+.056f),new Vector3(width*.38f,.006f,depth*.37f),kRoofStraw);
            for(int i=-1;i<=1;i+=2)
                VisualBox(r,"Beam",new Vector3(i*width*.42f,h*.5f,-depth*.38f),new Vector3(.008f,h,.009f),kWood);
        }

        void Cockpit(Transform pr)
        {
            VisualBox(pr,"Cockpit",new Vector3(0,.057f,.066f),new Vector3(.038f,.023f,.049f),kWindowOff)
                .localRotation=Quaternion.Euler(11,0,0);
            var engine = Disc(pr,"Cowling",new Vector3(0,.037f,.144f),.051f,.026f,kPlaneRed);
            engine.localRotation = Quaternion.Euler(90,0,0);
            var blade = VisualBox(pr,"Propeller",new Vector3(0,.037f,.175f),new Vector3(.007f,.069f,.004f),kWoodDark);
            m_Life.Propeller = blade;
            for (int sign=-1;sign<=1;sign+=2)
            {
                VisualBox(pr,"WingTip",new Vector3(sign*.192f,.078f,.005f),new Vector3(.034f,.008f,.067f),kPlaneRed);
                VisualBox(pr,"PontoonBrace",new Vector3(sign*.031f,.021f,.012f),new Vector3(.006f,.050f,.009f),kWoodDark)
                    .localRotation = Quaternion.Euler(0,0,sign*48);
            }
        }
#if UNITY_EDITOR
        // Bake once in an isolated preview scene. Keep an independent pivot for each
        // movable object, the propeller and the fish schools. No live scene edits.
        public static string BakeDeviceSet()
        {
            const string path = "Assets/SP01/Resources/Atoll/LagoonSet.prefab";
            const string library = "Assets/SP01/AtollGeometry.asset";
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            try
            {
                GameObject Root(string label)
                {
                    var go = new GameObject(label);
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go,scene);
                    return go;
                }
                var src = Root("Source").AddComponent<V5AtollJellyCase>();
                src.m_World = src.transform;
                src.m_Life = src.gameObject.AddComponent<V5AtollLife>();
                src.BuildScenery();
                var dst = Root("LagoonSet");
                var groups = new Dictionary<Transform,Transform>();
                groups[src.transform] = dst.transform;
                foreach (Transform t in src.transform)
                {
                    var piece = t.GetComponent<Sp01Piece>();
                    bool fish = t.name.StartsWith("FishSchool");
                    if (!piece && !fish && !t.TryGetComponent<BoxCollider>(out _)) continue;
                    string label = piece ? piece.pieceId : t.name;
                    var child = MakeHost(dst.transform,label,t.localPosition,t.localRotation);
                    groups[t] = child.transform;
                    if (t.TryGetComponent<BoxCollider>(out var col))
                    {
                        var hit = child.AddComponent<BoxCollider>();
                        hit.center = Vector3.Scale(col.center,t.localScale);
                        hit.size = Vector3.Scale(col.size,t.localScale);
                    }
                    if (t.Find("WarmLight") is Transform lamp)
                        MakeHost(child.transform,"WarmLight",lamp.localPosition,Quaternion.identity);
                }
                var blade = src.m_Life.Propeller;
                groups[blade] = MakeHost(groups[blade.parent],"Propeller",blade.localPosition,Quaternion.identity).transform;
                var batches = new Dictionary<(Transform parent, string role, Material mat),List<CombineInstance>>();
                var filters = src.GetComponentsInChildren<MeshFilter>();
                foreach (var filter in filters)
                {
                    var t=filter.transform;
                    var root=t;
                    while (!groups.ContainsKey(root)) root=root.parent;
                    var parent=groups[root];
                    string role=t.name;
                    if (role.StartsWith("Window")) role="Window";
                    else if (role!="Roof" && role!="Canopy" && role!="Cushion" && role!="Hull" &&
                             role!="WingTop" && role!="Frond") role="Body";
                    var material=filter.GetComponent<MeshRenderer>().sharedMaterial;
                    if (!UnityEditor.AssetDatabase.Contains(material)) throw new System.Exception("Missing palette asset: "+t.name);
                    var key=(parent,role,material);
                    if (!batches.TryGetValue(key,out var batch)) batches[key]=batch=new List<CombineInstance>();
                    batch.Add(new CombineInstance { mesh=filter.sharedMesh,
                        transform=parent.worldToLocalMatrix*t.localToWorldMatrix });
                }
                var saved = new Dictionary<string,Mesh>();
                foreach (var o in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(library))
                    if (o is Mesh m) saved[m.name]=m;
                bool hasLibrary = saved.Count>0;
                int count=0;
                foreach (var pair in batches)
                {
                    var (parent,role,material) = pair.Key;
                    string name="Lagoon_"+parent.name+"_"+role+"_"+material.name;
                    if (!saved.TryGetValue(name,out var mesh))
                    {
                        mesh = new Mesh { name=name };
                        if (!hasLibrary) { UnityEditor.AssetDatabase.CreateAsset(mesh,library); hasLibrary=true; }
                        else UnityEditor.AssetDatabase.AddObjectToAsset(mesh,library);
                    }
                    mesh.Clear();
                    mesh.CombineMeshes(pair.Value.ToArray(),true,true,false);
                    mesh.RecalculateBounds();
                    UnityEditor.EditorUtility.SetDirty(mesh);
                    var part = MakeHost(parent,role,Vector3.zero,Quaternion.identity);
                    part.AddComponent<MeshFilter>().sharedMesh=mesh;
                    var render=part.AddComponent<MeshRenderer>();
                    render.sharedMaterial=material;
                    render.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                    render.receiveShadows=false;
                    count++;
                }
                UnityEditor.AssetDatabase.SaveAssets();
                UnityEditor.PrefabUtility.SaveAsPrefabAsset(dst,path,out bool success);
                if (!success) throw new System.Exception("Lagoon prefab save failed");
                return "Atoll baked: "+filters.Length+" parts -> "+count+" batches, "+src.EntityCount+" editable";
            }
            finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
        }
#endif
    }
}
