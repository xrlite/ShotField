using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01GuideCard
    {
        Transform planPanel;
        TMPro.TextMeshPro planTitle;
        readonly List<string> candidates = new();
        int planIndex;
        void BuildPlan()
        {
            Button(panel,"plan","建景提案",.29f,.04f,.20f);
            planPanel = Child(panel,"Proposal",-.055f);
            if (!Application.isMobilePlatform) planPanel.localPosition = new Vector3(-.82f,-.25f,0);
            if (!Application.isMobilePlatform)
            {
                var plate = Sp01RailGfx.Plate("ProposalSurface",planPanel,new Vector2(.84f,.16f),
                    ShotField.RuntimeUI.SpatialUiKit.Window,.015f,ShotField.RuntimeUI.SpatialUiKit.CornerWindow);
                plate.localPosition = new Vector3(0,-.04f,.015f);
            }
            planTitle = Text(planPanel,"",0f,.84f,Sp01RailGfx.Role.Body);
            Button(planPanel,"planapply","添加此项",-.22f,-.078f,.20f,true);
            Button(planPanel,"plannext","换一项",0,-.078f,.18f);
            Button(planPanel,"plancancel","取消",.22f,-.078f,.18f);
            planPanel.gameObject.SetActive(false);
        }

        string PlanAction(string action)
        {
            if (!planPanel || Sp01ToolRail.Recording || Sp01Session.Replaying) return "请先返回沙盘";
            if (action=="plancancel") { planPanel.gameObject.SetActive(false); candidates.Clear(); return "已取消"; }
            if (action=="plan")
            {
                candidates.Clear();
                planIndex=0;
                var ai=FindAnyObjectByType<Sp01AiBridge>();
                if (!ai) return "提案服务未就绪";
                var proposal=ai.lastProposal;
                candidates.Add("ground 地面");
                if (proposal==null || proposal.characters?.Count>0) candidates.Add("actor 演员");
                if (proposal?.characters?.Count>1) candidates.Add("extra 群演");
                if (proposal?.props!=null)
                    foreach (var prop in proposal.props)
                    {
                        string name=prop?.name ?? "";
                        string entry=name.Contains("伞")?"umbrella 雨伞":name.Contains("手机")?"phone 手机":
                            name.Contains("袋")||name.Contains("包")?"bag 提袋":null;
                        if (entry!=null && !candidates.Contains(entry)) candidates.Add(entry);
                    }
                candidates.Add("block 方块");
                planPanel.gameObject.SetActive(true);
                planSource=proposal==null?"基础建景":proposal.source=="live"?"在线提案":"离线模板";
            }
            if (!planPanel.gameObject.activeSelf || candidates.Count==0) return "请先预览";
            if (action=="plannext") planIndex=(planIndex+1)%candidates.Count;
            if (action=="planapply")
            {
                var tools=FindAnyObjectByType<Sp01WorldTools>();
                if (!tools) return "建景工具未就绪";
                string result=tools.Run(candidates[planIndex].Split(' ')[0]);
                planPanel.gameObject.SetActive(false);
                candidates.Clear();
                return result;
            }
            planTitle.text=planSource+" · "+(planIndex+1)+"/"+candidates.Count+"  添加"+candidates[planIndex].Split(' ')[1]+"？可撤销";
            var board=Sp01Storyboard.Load();
            if (board!=null) planTitle.text+="\n分镜已入项目："+board.Summary;
            return planTitle.text;
        }
        string planSource;
    }
}
