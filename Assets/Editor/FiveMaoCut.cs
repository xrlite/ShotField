#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ShotField.EditorTools
{
    public sealed partial class FiveMaoCut : IDisposable
    {
        public static readonly int[] ShotNumbers = { 7, 8, 9, 10, 11, 12, 13, 14 };
        public static readonly float[] Duration = { 8, 6, 10, 5, 5, 6, 5, 7 };
        private static readonly int[] Focal = { 29, 85, 48, 60, 50, 38, 40, 35 };
        private static readonly Vector3 LinWindow = new(1.65f, 0, 1.43f);
        private static readonly Vector3 ZhouEnd = new(2.82f, -.105f, -4.50f);
        private static readonly Vector3 WorkerMark = new(3.65f, -.105f, -4.34f);
        private static readonly Vector3 ZhouInside = new(.68f, 0, 1.53f);
        private readonly Transform umbrella, bag, towel, phone, one, two, rain, coins, catArm, wipe;
        private readonly Vector3 phoneScale, bagScale, towelScale;
        private readonly FiveMaoWalkPose lin, zhou, worker;
        private readonly DepthOfField dof;
        public readonly Camera Camera;
        private readonly Transform _set;

        public FiveMaoCut(Transform set)
        {
            _set=set;
            umbrella=Find(set,"CrookedUmbrella"); bag=Find(set,"RainFoodBag"); towel=Find(set,"StripedTowel");
            phone=Find(set,"CrackedPhone"); one=Find(set,"Battery_1"); two=Find(set,"Battery_2");
            rain=Find(set,"SlantRain"); coins=Find(set,"TwoDimes"); catArm=Find(set,"CatRaisedArm");
            wipe=Find(set,"CondensationOutsideWipe");
            phoneScale=phone.localScale; bagScale=bag.localScale; towelScale=towel.localScale;
            Camera=Find(set,"FiveMaoFilmCamera").GetComponent<Camera>();
            var volume=Camera.GetComponent<Volume>();
            dof=volume?.profile?.components.OfType<DepthOfField>().FirstOrDefault();
            const string folder="Assets/Starter Assets/Runtime/ThirdPersonController/Character/Animations/";
            var walk=FindClip(folder+"Locomotion--Walk_N.anim.fbx");
            var idle=FindClip(folder+"Stand--Idle.anim.fbx");
            lin=new FiveMaoWalkPose(Find(set,"LinMo"),idle,walk);
            zhou=new FiveMaoWalkPose(Find(set,"Zhou"),idle,walk);
            worker=new FiveMaoWalkPose(Find(set,"SanitationWorker"),idle,walk);
        }

        private static AnimationClip FindClip(string path) =>
            AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(x=>!x.name.StartsWith("__preview__"))
            ?? throw new InvalidOperationException("Missing animation clip: "+path);

        private static Transform Find(Transform root,string name)
        {
            var t=root.GetComponentsInChildren<Transform>(true).FirstOrDefault(x=>x.name==name);
            if(t==null)throw new InvalidOperationException("FiveMao missing: "+name);
            return t;
        }

        internal static void CreateCameras(Transform root)
        {
            var t=FiveMaoSetBuilder.Group("FiveMaoFilmCamera",root);
            t.tag="MainCamera";
            var cam=t.gameObject.AddComponent<Camera>();
            cam.clearFlags=CameraClearFlags.SolidColor;
            cam.backgroundColor=new Color(.075f,.11f,.15f);
            cam.nearClipPlane=.025f; cam.farClipPlane=50; cam.allowHDR=true;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing=true;
            var v=t.gameObject.AddComponent<Volume>(); v.isGlobal=true; v.priority=10;
            var profile=ScriptableObject.CreateInstance<VolumeProfile>();
            var depth=profile.Add<DepthOfField>(true);
            depth.mode.Override(DepthOfFieldMode.Bokeh);
            depth.focalLength.Override(50); depth.aperture.Override(4); depth.focusDistance.Override(5);
            AssetDatabase.CreateAsset(profile,FiveMaoSetBuilder.ArtFolder+"/FiveMaoFilmVolume.asset");
            AssetDatabase.AddObjectToAsset(depth,profile); v.sharedProfile=profile;
            var folder=FiveMaoSetBuilder.Group("CameraCuts",root);
            using var cut=new FiveMaoCut(root);
            for(int i=0;i<ShotNumbers.Length;i++)
            {
                var mark=FiveMaoSetBuilder.Group($"Shot_{ShotNumbers[i]:00}",folder);
                cut.Apply(i,0);
                mark.SetPositionAndRotation(cam.transform.position,cam.transform.rotation);
            }
            cut.Apply(2,.61f);
            cut.Polish(root);
        }

        private void Polish(Transform root)
        {
            foreach(var actorName in new[]{"LinMo","Zhou"})
                foreach(var bone in Find(root,actorName).GetComponentsInChildren<Transform>(true))
                    if(bone.name.Contains("cornea")||bone.name.Contains("outerEye")) bone.localScale=Vector3.one*.80f;
            var backpack=Find(root,"LinMo").Find("Lin backpack");
            if(backpack!=null) backpack.gameObject.SetActive(false);
            var r=wipe.GetComponent<Renderer>();
            if(r!=null&&r.material.HasProperty("_BaseColor"))
            {
                var c=r.material.GetColor("_BaseColor"); c.a=.18f; r.material.SetColor("_BaseColor",c);
            }
        }

        public void Seek(float seconds)
        {
            int index=0;
            while(index<Duration.Length-1 && seconds>=Duration[index]) seconds-=Duration[index++];
            Apply(index,Mathf.Clamp01(seconds/Duration[index]));
        }

        public void Apply(int index,float t)
        {
            float seconds=t*Duration[index];
            SetContinuity(index,t,seconds);
            Vector3 p, target, up=Vector3.up;
            float focus, aperture=4;
            switch(ShotNumbers[index])
            {
                case 7:
                    var runner=CrossStreet(t,seconds);
                    p=runner+new Vector3(-2.72f,Mathf.Lerp(1.35f,1.72f,t),1.69f);
                    p.z=Mathf.Min(-.24f,p.z);
                    target=runner+new Vector3(.15f,1.13f,-.12f); focus=Vector3.Distance(p,target);
                    break;
                case 8:
                    target=FiveMaoSetBuilder.Lamp+new Vector3(-.47f,2.87f,0);
                    var scratch=FiveMaoSetBuilder.Scratch;
                    p=scratch+(scratch-target).normalized*1.15f;
                    focus=Mathf.Lerp(1.15f,Vector3.Distance(p,target),Ease(.12f,.83f,t));
                    aperture=2; break;
                case 9:
                    DeliverBag(t,seconds);
                    target=Vector3.Lerp(ZhouEnd,WorkerMark,.52f)+Vector3.up*1.12f;
                    p=new(1.77f+t*.04f,1.55f,2.58f-t*.23f);
                    focus=Vector3.Distance(p,target); aperture=3.5f; break;
                case 10:
                    lin.LookToward(ZhouEnd+Vector3.up*1.43f,Mathf.Lerp(.25f,.70f,Ease(.12f,.86f,t)));
                    target=lin.Head+new Vector3(.015f,.045f,-.025f);
                    p=target+new Vector3(.59f,.035f,-.58f-t*.06f);
                    focus=Vector3.Distance(p,target); aperture=3.8f; break;
                case 11:
                    p=new(2.88f,Mathf.Lerp(1.28f,.99f,t),1.27f);
                    target=Vector3.Lerp(new(2.28f,1.075f,.33f),new(2.50f,.38f,.23f),Ease(0,1,t));
                    focus=Vector3.Distance(p,target); aperture=5.6f; break;
                case 12:
                    PassTowel(t,seconds);
                    p=new(1.18f,1.43f,3.44f-t*.12f); target=new(1.16f,1.22f,1.43f);
                    focus=Vector3.Distance(p,target); aperture=5.6f; break;
                case 13:
                    p=new(2.420f,1.80f,1.22f); target=new(2.370f,1.05f,.45f); up=Vector3.forward; focus=1.05f; aperture=6f; break;
                default:
                    var exit=LeaveStore(t,seconds);
                    p=exit+new Vector3(-.42f,1.31f+t*.28f,-3.22f);
                    target=exit+Vector3.up*.96f; focus=Vector3.Distance(p,target); break;
            }
            Camera.transform.SetPositionAndRotation(p,Quaternion.LookRotation(target-p,up));
            Camera.fieldOfView=2*Mathf.Atan(10.125f/Focal[index])*Mathf.Rad2Deg;
            Camera.aspect=16f/9f;
            if(dof!=null){dof.focalLength.value=Focal[index]; dof.aperture.value=aperture; dof.focusDistance.value=focus;}
        }

        internal FiveMaoFilmSkin FreezeSkins() => new FiveMaoFilmSkin(_set);

        public void Dispose()
        {
            lin.Dispose(); zhou.Dispose(); worker.Dispose();
        }
    }
}
#endif
