#if UNITY_EDITOR
using UnityEngine;

namespace ShotField.EditorTools
{
    public sealed partial class FiveMaoCut
    {
        private static float Ease(float a,float b,float t) => Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(a,b,t));

        private void SetContinuity(int index,float t,float seconds)
        {
            lin.Sample(LinWindow,new Vector3(.22f,0,-1),seconds);
            zhou.Sample(index<=2?ZhouEnd:ZhouInside,Vector3.right,seconds+.24f);
            worker.Sample(WorkerMark,Vector3.left,seconds+.52f);
            umbrella.gameObject.SetActive(index<=2);
            bag.gameObject.SetActive(index<=2);
            towel.gameObject.SetActive(index==5 || index==7);
            phone.gameObject.SetActive(true);
            phone.localScale=phoneScale;
            bag.localScale=bagScale*.79f;
            towel.localScale=towelScale;
            phone.SetPositionAndRotation(FiveMaoSetBuilder.Phone,Quaternion.identity);
            if(index<=2) HoldUmbrella(zhou,1f);
            var hand=index==0?zhou.Hand(false):worker.Hand(true);
            bag.SetPositionAndRotation(hand+Vector3.down*.12f,Quaternion.identity);
            bool charged=index>=6 && (index>6 || t>=.44f);
            one.gameObject.SetActive(!charged); two.gameObject.SetActive(charged);
            coins.gameObject.SetActive(index>=6 && (index>6 || t>.65f));
            catArm.localRotation=Quaternion.Euler(0,0,15f*Mathf.Sin(Mathf.Floor(seconds*4f)*.65f));
            foreach(var mesh in catArm.GetComponentsInChildren<Renderer>(true)) mesh.enabled=index!=6;
            rain.localPosition=Vector3.down*Mathf.Repeat(seconds*1.8f,1.9f);
        }

        private Vector3 CrossStreet(float t,float seconds)
        {
            var start=new Vector3(.04f,-.105f,-1.47f);
            var turn=new Vector3(-.16f,-.105f,-4.34f);
            var halfway=Vector3.Lerp(start,turn,Mathf.Min(1,t/.53f));
            Vector3 p=t<.53f?halfway:Vector3.Lerp(turn,ZhouEnd,Mathf.InverseLerp(.53f,1,t));
            // Smooth the turn through the corner and let the last steps settle before the cut.
            float blend=Ease(.44f,.63f,t);
            var incoming=(turn-start).normalized;
            var outgoing=(ZhouEnd-turn).normalized;
            var facing=Vector3.Slerp(incoming,outgoing,blend);
            float meters=t<.53f?Vector3.Distance(start,p):Vector3.Distance(start,turn)+Vector3.Distance(turn,p);
            float walking=1f-Ease(.91f,1,t);
            zhou.Sample(p,facing,seconds,meters,walking);
            zhou.LookToward(WorkerMark+Vector3.up*1.3f,Ease(.68f,.95f,t)*.62f);
            HoldUmbrella(zhou,1f);
            Vector3 wrist=zhou.Hand(false);
            bag.SetPositionAndRotation(wrist+Vector3.down*.12f,Quaternion.Euler(0,0,5f*Mathf.Sin(meters*5f)));
            return p;
        }

        private void HoldUmbrella(FiveMaoWalkPose actor,float amount)
        {
            var grip=actor.Shoulder+actor.Right*.22f+actor.Forward*.23f-Vector3.up*.14f;
            actor.Reach(true,grip,amount);
            var rotation=Quaternion.Euler(7,0,-16);
            umbrella.SetPositionAndRotation(actor.Hand(true)-rotation*new Vector3(.02f,-.68f,0),rotation);
        }

        private void DeliverBag(float t,float seconds)
        {
            var linMark=LinWindow+Vector3.left*.13f;
            lin.Sample(linMark,Vector3.back,seconds);
            lin.LookToward(WorkerMark+Vector3.up,0.8f);
            var exchange=(ZhouEnd+WorkerMark)*.5f+new Vector3(0,1.20f,-.07f);
            float reach=Ease(.12f,.46f,t)*(1f-Ease(.62f,.86f,t));
            zhou.LookToward(worker.Head,.78f);
            worker.LookToward(zhou.Head,.62f);
            zhou.Reach(false,exchange,reach);
            worker.Reach(true,exchange+new Vector3(.025f,0,0),reach);
            Vector3 grip=Vector3.Lerp(zhou.Hand(false),worker.Hand(true),Ease(.48f,.62f,t));
            bag.SetPositionAndRotation(grip+Vector3.down*.12f,Quaternion.Euler(0,22,3f));
            HoldUmbrella(zhou,1f);
        }

        private void PassTowel(float t,float seconds)
        {
            var linMark=LinWindow+Vector3.left*.055f;
            var zhouMark=ZhouInside+Vector3.right*.11f;
            lin.Sample(linMark,Vector3.left,seconds+.32f);
            zhou.Sample(zhouMark,Vector3.right,seconds);
            var exchange=(linMark+zhouMark)*.5f+new Vector3(0,1.17f,-.055f);
            var shoulder=lin.Shoulder+lin.Right*.13f+lin.Forward*.07f-Vector3.up*.09f;
            float lift=Ease(.65f,.89f,t);
            lin.LookToward(exchange,.62f);
            zhou.LookToward(lin.Head,.62f);
            zhou.Reach(true,exchange,Ease(.12f,.42f,t)*(1f-Ease(.60f,.82f,t)));
            lin.Reach(false,Vector3.Lerp(exchange+Vector3.right*.024f,shoulder,lift),
                Ease(.24f,.45f,t)*(1f-Ease(.91f,1f,t)));
            var hand=Vector3.Lerp(zhou.Hand(true),lin.Hand(false),Ease(.45f,.59f,t));
            var rotation=Quaternion.Euler(77f-48f*lift,14f,13f+34f*lift);
            var edge=rotation*Vector3.Scale(new Vector3(0,0,-.12f),towel.localScale);
            towel.SetPositionAndRotation(Vector3.Lerp(hand-edge,shoulder,Ease(.86f,.98f,t)),rotation);
        }

        private Vector3 LeaveStore(float t,float seconds)
        {
            var a=new Vector3(.03f,0,1.35f);
            var b=new Vector3(-.25f,0,.41f);
            var c=new Vector3(-.19f,-.105f,-3.05f);
            Vector3 p=Vector3.Lerp(Vector3.Lerp(a,b,t),Vector3.Lerp(b,c,t),t);
            float entryRise=.02f*Ease(-.02f,.17f,-p.z);
            p.y=entryRise-.125f*Ease(1.10f,1.47f,-p.z);
            float meters=Vector3.Distance(a,p);
            lin.Sample(p,(Vector3.Lerp(b-a,c-b,t)).normalized,seconds,meters,.72f+.28f*Ease(0,.22f,t));
            lin.LookToward(p+new Vector3(.20f,.84f,-.54f),.45f*(1f-Ease(.50f,.78f,t)));
            lin.Reach(true,lin.Shoulder+lin.Right*.18f+lin.Forward*.33f-Vector3.up*.25f);
            towel.localScale=towelScale;
            towel.SetPositionAndRotation(lin.Shoulder-lin.Right*.14f-Vector3.up*.13f,
                Quaternion.LookRotation(lin.Forward)*Quaternion.Euler(42f,0f,62f));
            phone.localScale=phoneScale*.70f;
            phone.SetPositionAndRotation(lin.Hand(true)+lin.Forward*.061f-lin.Right*.014f+Vector3.up*.012f,
                Quaternion.LookRotation(lin.Forward)*Quaternion.Euler(-18f,1f,6f));
            return p;
        }
    }
}
#endif
