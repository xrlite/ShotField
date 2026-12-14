// 分镜段落：把 AI 提案里的镜头表写成项目文档的一段，让创意真正落进项目数据。
//
// 边界：只做「提案镜头表 → 项目文档段落」的搬运，不新建第二套镜头真相；
// 实际拍摄的条次仍由 ShotPassportStore 负责，这里只是计划镜头（Shot）。

using System;
using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    [Serializable]
    public sealed class StoryboardShotDto
    {
        public string shotId = "";
        public string summary = "";
        public int characterCount;
        public string characters = "";
        public int cameraStyle;
        public string note = "";
    }

    [Serializable]
    public sealed class StoryboardDto
    {
        public string title = "";
        public string sceneTitle = "";
        public string source = "";
        public List<StoryboardShotDto> shots = new List<StoryboardShotDto>();

        public string Summary => shots == null || shots.Count == 0
            ? "暂无分镜"
            : shots.Count + " 镜｜" + (shots[0].shotId ?? "") + " " + Trim(shots[0].summary, 16);

        static string Trim(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string flat = text.Replace('\n', ' ').Replace('\r', ' ');
            return flat.Length <= max ? flat : flat.Substring(0, max) + "…";
        }
    }

    public static class Sp01Storyboard
    {
        /// <summary>提案 → 分镜段落。提案为空或没有镜头时返回 null。</summary>
        public static StoryboardDto FromProposal(ProposalContractDto c)
        {
            if (c == null || c.shots == null || c.shots.Count == 0) return null;
            var b = new StoryboardDto
            {
                title = c.projectTitle ?? "",
                source = c.source ?? "",
                sceneTitle = c.scenes != null && c.scenes.Count > 0 ? c.scenes[0]?.title ?? "" : ""
            };
            for (int i = 0; i < c.shots.Count; i++)
            {
                var s = c.shots[i];
                if (s == null) continue;
                b.shots.Add(new StoryboardShotDto
                {
                    shotId = s.shotId ?? "",
                    summary = s.summary ?? "",
                    characterCount = s.characterCount,
                    characters = s.characters != null ? string.Join("、", s.characters) : "",
                    cameraStyle = (int)s.cameraStyle,
                    note = s.note ?? ""
                });
            }
            return b.shots.Count > 0 ? b : null;
        }

        /// <summary>写进项目文档；首页不写，提案为空不写。</summary>
        public static void Save(StoryboardDto board)
        {
            if (board == null || Sp01Projects.Home) return;
            var doc = ProjectDocumentStore.LoadOrCreate();
            doc.storyboardJson = JsonUtility.ToJson(board);
            ProjectDocumentStore.Save(doc);
            Debug.Log("[SP01] storyboard saved shots=" + board.shots.Count);
        }

        public static StoryboardDto Load()
        {
            if (!ProjectDocumentStore.TryLoad(out var doc) || string.IsNullOrEmpty(doc.storyboardJson)) return null;
            try { return JsonUtility.FromJson<StoryboardDto>(doc.storyboardJson); }
            catch { return null; }
        }
    }
}
