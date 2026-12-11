#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShotField.EditorTools
{
    public static partial class FiveMaoSetBuilder
    {
        private static void BuildGlazing(Transform room)
        {
            var water = RefineWindowMaterial();
            var pane = Shape("WindowPane", PrimitiveType.Quad,new(2.25f,1.45f,0),new(3.5f,2.16f,1f),water,room);
            pane.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            var fog = Surface("Condensation", "708A98", .52f, 0, .18f);
            var v = new List<Vector3>(); var indices = new List<int>();
            var rng = new System.Random(420);
            for (int i = 0; i < 380; i++)
            {
                float x = .52f + (float)rng.NextDouble() * 3.46f;
                float y = .42f + (float)rng.NextDouble() * 2.07f;
                if (Mathf.Abs(y-Scratch.y + (x-Scratch.x)*.021f) < .17f && x <= 2.60f) continue;
                float w = .004f + (float)rng.NextDouble()*.011f;
                float h = .009f + (float)rng.NextDouble()*.064f;
                Vector3 p = new(x,y,.011f);
                int j=v.Count;
                v.Add(p+new Vector3(-w,-h,0)); v.Add(p+new Vector3(0,h,0)); v.Add(p+new Vector3(w,-h,0));
                v.Add(p+new Vector3(0,-h*1.3f,0));
                indices.AddRange(new[]{j,j+1,j+2,j,j+2,j+3});
            }
            var drops = MeshObject("CondensationOutsideWipe",room,v,indices,MeshTopology.Triangles,fog);
            drops.GetComponent<MeshRenderer>().shadowCastingMode=ShadowCastingMode.Off;
            var mark=Group("Window_Wipe_Anchor",room); mark.localPosition=Scratch;
        }

        private static Transform MeshObject(string name, Transform parent,List<Vector3> verts,List<int> indices,MeshTopology topology,Material mat)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts); mesh.SetIndices(indices,topology,0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh,ArtFolder+"/"+name+".asset");
            var go=Group(name,parent);
            go.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=go.gameObject.AddComponent<MeshRenderer>(); r.sharedMaterial=mat; r.shadowCastingMode=ShadowCastingMode.Off;
            return go;
        }

        private static void BuildDressing()
        {
            var room=Group("Store_Dressing");
            var zinc=Surface("BrushedSteel","79858A",.57f,.55f);
            var charcoal=Surface("Rubber","232728",.38f);
            var wood=Surface("Laminate","82685B",.42f);
            var top=Surface("CounterEdge","AAA08A",.44f);
            Box("A till body",new(-2.58f,.47f,2.15f),new(2.68f,.94f,.74f),wood,room);
            Box("A till worktop",new(-2.58f,1.02f,2.15f),new(2.8f,.06f,.80f),top,room);
            Box("A register",new(-3.19f,1.16f,2.12f),new(.44f,.22f,.30f),charcoal,room);
            Box("A food tray",new(-1.81f,1.08f,2.20f),new(.49f,.09f,.31f),zinc,room);
            var food=Surface("Oden","BD9253",.47f);
            for(int i=0;i<7;i++) Shape("Oden piece "+i,PrimitiveType.Sphere,new(-1.99f+i*.056f,1.139f,2.17f),new(.061f,.04f,.09f),food,room);
            var colors=new[]{Surface("PackCream","C1AB81"),Surface("PackSage","546F69"),Surface("PackBrick","8C524B"),Surface("PackSilver","9FAEAD")};
            for(int row=0;row<5;row++)
            {
                Box("A shelf "+row,new(-2.65f,.26f+row*.43f,3.57f),new(2.75f,.045f,.43f),charcoal,room);
                for(int i=0;i<14;i++)
                {
                    float h=.13f+((i*7+row*3)%7)*.017f;
                    Box("Shelf carton",new(-3.90f+i*.183f,.288f+row*.43f+h*.5f,3.43f),new(.119f,h,.16f),colors[(i+row*3)%4],room);
                }
            }
            Box("A shelf back", new(-2.65f,1.25f,3.79f),new(2.79f,2.4f,.06f),wood,room);
            Box("B window bar worktop",new(2.19f,.976f,.42f),new(3.2f,.048f,.45f),wood,room);
            for(int i=0;i<2;i++)
            {
                float x=1.42f+i*1.29f;
                Shape("B stool seat",PrimitiveType.Cylinder,new(x,.70f,.92f),new(.38f,.036f,.38f),charcoal,room);
                for(int side=-1;side<=1;side+=2)
                    Bar("B stool leg",new(x+side*.15f,0,.88f),new(x+side*.09f,.68f,.94f),.035f,zinc,room);
            }
            Box("Socket plate",new(2.49f,.35f,.202f),new(.125f,.095f,.025f),top,room);
            var tag=Surface("Tape","D1AF69",.45f);
            Box("Tape 5 Mao",new(2.49f,.447f,.215f),new(.175f,.048f,.007f),tag,room);
            Label("5 mao price","5 MAO",new(2.49f,.446f,.220f),Vector3.back,.013f,Color.black,room);
            BuildHandProps(room,zinc,charcoal,top);
            BuildStreetDressing();
        }

        private static void BuildStreetDressing()
        {
            var street=Group("Street_Dressing");
            var frame=Surface("AnodizedFrames","222B30",.46f,.35f);
            var green=Surface("TrikePaint","4C6356",.52f,.2f);
            Box("Sanitation cart bed",new(4.01f,.46f,-5.17f),new(.94f,.30f,.56f),green,street);
            Box("Sanitation cart cargo",new(4.16f,.655f,-5.17f),new(.55f,.14f,.49f),frame,street);
            for(int wheel=0;wheel<3;wheel++) Shape("Trike wheel",PrimitiveType.Cylinder,
                new(3.57f+wheel*.43f,.215f,-5.18f+(wheel==2?.21f:-.21f)),new(.42f,.055f,.42f),frame,street).localRotation=Quaternion.Euler(90,0,0);
            var wet = Surface("RainGlint","718998",.6f,0,.34f);
            var v=new List<Vector3>(); var ids=new List<int>();
            var rng=new System.Random(614);
            for(int i=0;i<320;i++)
            {
                float x=-5.8f + (float)rng.NextDouble()*11.6f;
                float z=-.78f-(float)rng.NextDouble()*5.15f;
                float y=(float)rng.NextDouble()*6f;
                var a=new Vector3(x,y,z); var b=new Vector3(x+.024f,y-.16f,z+.011f);
                var s=Vector3.Cross(b-a,Vector3.back).normalized*.003f;
                int k=v.Count;
                v.Add(a-s); v.Add(a+s); v.Add(b+s); v.Add(b-s);
                ids.Add(k); ids.Add(k+1); ids.Add(k+2); ids.Add(k); ids.Add(k+2); ids.Add(k+3);
            }
            MeshObject("SlantRain",street,v,ids,MeshTopology.Triangles,wet);
        }

        private static void BuildActors()
        {
            var model=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Characters/Biped_Humanoid.fbx");
            var cast=Group("Cast");
            AddActor(model,cast,"LinMo",new(1.64f,0,1.05f),Surface("LinCharcoal","454B4F"),170f);
            AddActor(model,cast,"Zhou",new(-.23f,0,1.15f),Surface("ZhouIndigo","354B63"),175f);
            var cleaner=AddActor(model,cast,"SanitationWorker",new(3.48f,-.06f,-5.37f),Surface("WorkerParkacoat","92915C"),115f);
            cleaner.localScale=new Vector3(.91f,.78f,.96f);
            var reflective=Surface("Reflector","CFCEAC",.61f,0,.25f);
            Box("Raincoat back reflector",new(0,1.20f,-.131f),new(.34f,.05f,.028f),reflective,cleaner);
            var lin=cast.Find("LinMo");
            Box("Lin backpack",new(0,1.20f,-.132f),new(.32f,.41f,.13f),Surface("LinPack","1D242A"),lin);
        }

        private static Transform AddActor(GameObject model,Transform cast,string name,Vector3 position,Material material,float yaw)
        {
            var node=Group(name,cast);
            node.localPosition=position; node.localRotation=Quaternion.Euler(0,yaw,0);
            var instance=(GameObject)PrefabUtility.InstantiatePrefab(model,node);
            instance.name="Biped";
            foreach(var r in instance.GetComponentsInChildren<SkinnedMeshRenderer>())
                if (r.name=="genMan_1")
                {
                    var slots=r.sharedMaterials;
                    for(int i=0;i<slots.Length;i++) slots[i]=material;
                    r.sharedMaterials=slots;
                }
            return node;
        }
    }
}
#endif
