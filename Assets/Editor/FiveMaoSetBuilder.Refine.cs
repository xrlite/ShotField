#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ShotField.EditorTools
{
    public static partial class FiveMaoSetBuilder
    {
        private static Material RefineWindowMaterial()
        {
            var shader=Shader.Find("ShotField/Previs/WindowTint");
            if(shader==null||!shader.isSupported)throw new System.InvalidOperationException("WindowTint shader unavailable.");
            var mat=Surface("GlassBlue","80A4AD");
            mat.shader=shader;
            mat.SetColor("_BaseColor",new Color(.29f,.44f,.52f,.079f));
            mat.renderQueue=3000;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        public static string Refine()
        {
            var scene=SceneManager.GetActiveScene();
            if(scene.path!=ScenePath||EditorApplication.isPlayingOrWillChangePlaymode) return "Open FiveMaoNight in Edit Mode.";
            var set=scene.GetRootGameObjects().FirstOrDefault(x=>x.name=="FiveMao_Night_Set");
            if(set==null)return "Missing FiveMao_Night_Set.";
            root=set.transform;
            var all=root.GetComponentsInChildren<Transform>(true);
            var pane=all.FirstOrDefault(x=>x.name=="WindowPane")?.GetComponent<Renderer>();
            if(pane==null)return "Missing WindowPane.";
            pane.sharedMaterial=RefineWindowMaterial();
            foreach(var text in set.GetComponentsInChildren<TextMesh>(true))
            {
                if(text.name=="Battery readout")text.characterSize=.0060f;
                if(text.name=="5 mao price")text.characterSize=.0026f;
                if(text.name=="24 hour sign")text.characterSize=.017f;
            }
            var key=all.FirstOrDefault(x=>x.name=="Streetlamp pool")?.GetComponent<Light>();
            if(key!=null){key.intensity=15f; key.spotAngle=90;}
            if(root.Find("Lighting/Window amber return")==null)
                LightAt("Window amber return",new(2.13f,1.88f,.28f),new(1.48f,1.51f,1.04f),3300,1.65f,3f,LightType.Spot);
            if(root.Find("C_Distance_Facades")==null) BuildBackdrop();
            var iris=Surface("IrisGranite","40464A",.23f);
            foreach(var renderer in set.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if(renderer.name.Contains("corneaEye"))renderer.enabled=false;
                if(renderer.name.Contains("outerEye"))renderer.sharedMaterial=iris;
            }
            if(root.Find("LampFixtureGlow")==null)
            {
                var lens=Surface("StreetlampLens","FFD79E",.35f,0,11f);
                lens.SetColor("_EmissionColor",new Color(4.4f,1.65f,.54f));
                EditorUtility.SetDirty(lens);
                Box("LampFixtureGlow",Lamp+new Vector3(-.47f,2.821f,0),new(.274f,.019f,.216f),lens);
            }
            if(root.Find("Lighting/Street reflector")==null)
                LightAt("Street reflector",new(.59f,2.3f,-3.22f),new(2.8f,.8f,-5.03f),5700,2.0f,6f,LightType.Point);
            using var cut=new FiveMaoCut(root);
            cut.Apply(2,.61f);
            EditorSceneManager.MarkSceneDirty(scene);
            bool saved=EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            return $"scene refined and saved={saved}; glass={pane.sharedMaterial.shader.name}; dirty={scene.isDirty}";
        }

        private static void BuildBackdrop()
        {
            var back=Group("C_Distance_Facades");
            var baseTone=Surface("NightBrick","253645",.33f);
            var sideTone=Surface("NightConcrete","394B58",.29f);
            var black=Surface("WindowDark","1B2834",.48f);
            var dim=Surface("WindowDwell","657966",.40f,0,.29f);
            for(int i=0;i<5;i++)
            {
                float x=-6.2f+i*2.95f;
                float h=3.3f+(i%3)*.88f;
                Box("Distant building "+i,new(x,h*.5f,-7.7f),new(2.80f,h,.55f),i%2==0?baseTone:sideTone,back);
                for(int row=0;row<3;row++)
                    for(int col=0;col<3;col++)
                        Box("Distant window",new(x-.80f+col*.81f,1.05f+row*.85f,-7.409f),
                            new(.42f,.30f,.026f),(i+row*3+col*2)%7==0?dim:black,back);
            }
            var wet=Surface("GutterWater","294049",.91f,.12f);
            for(int i=0;i<12;i++)
            {
                var slick=Shape("Puddle",PrimitiveType.Cylinder,new(-4.4f+(i%6)*1.7f,-.092f,-1.34f-(i/6)*4.32f),
                    new(.75f+(i%3)*.28f,.003f,.35f),wet,back);
                slick.localRotation=Quaternion.Euler(0,i*19f,0);
            }
        }
    }
}
#endif
