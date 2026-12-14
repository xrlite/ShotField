// 镜头序列：剪辑台里「A→B→A」的多镜头顺序，落进项目文档，导出时按它拼成一条成片。
//
// 边界：只管顺序，不改任何镜头记录、不动相机与演员；每段仍用该机位自己已存的轨迹。
// 段数上限 8，避免一条序列把导出时间拖到不可接受。

using System;
using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    [Serializable]
    public sealed class Sp01SequenceDto
    {
        public List<string> shots = new List<string>();
    }

    public static class Sp01Sequence
    {
        public const int MaxShots = 8;

        /// <summary>读当前项目的序列；没有就返回空序列（不写盘）。</summary>
        public static Sp01SequenceDto Load()
        {
            if (!ProjectDocumentStore.TryLoad(out var doc) || string.IsNullOrEmpty(doc.sequenceJson))
                return new Sp01SequenceDto();
            try { return JsonUtility.FromJson<Sp01SequenceDto>(doc.sequenceJson) ?? new Sp01SequenceDto(); }
            catch { return new Sp01SequenceDto(); }
        }

        static void Save(Sp01SequenceDto seq)
        {
            if (Sp01Projects.Home) return;
            var doc = ProjectDocumentStore.LoadOrCreate();
            doc.sequenceJson = JsonUtility.ToJson(seq);
            ProjectDocumentStore.Save(doc);
        }

        public static string Add(string cam)
        {
            var seq = Load();
            if (seq.shots.Count >= MaxShots) return "序列已满 " + MaxShots + " 段，先清空再排";
            seq.shots.Add(cam);
            Save(seq);
            return Describe(seq);
        }

        public static string RemoveLast()
        {
            var seq = Load();
            if (seq.shots.Count == 0) return "序列为空";
            seq.shots.RemoveAt(seq.shots.Count - 1);
            Save(seq);
            return Describe(seq);
        }

        public static string Clear()
        {
            var seq = Load();
            seq.shots.Clear();
            Save(seq);
            return Describe(seq);
        }

        public static string Describe() => Describe(Load());

        static string Describe(Sp01SequenceDto seq)
        {
            if (seq == null || seq.shots == null || seq.shots.Count == 0) return "序列为空 · 点「＋A 机 / ＋B 机」排镜头";
            return "序列：" + string.Join(" → ", seq.shots) + " · " + seq.shots.Count + " 段";
        }
    }
}
