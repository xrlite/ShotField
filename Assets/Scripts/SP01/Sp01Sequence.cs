// 镜头序列：剪辑台里「A→B→A」的多镜头顺序与每段的起止裁剪，落进项目文档，
// 导出时按它拼成一条成片。
//
// 边界：只管顺序与裁剪，不改任何镜头记录、不动相机与演员；每段仍用该机位自己已存的轨迹。
// 段数上限 8，避免一条序列把导出时间拖到不可接受。

using System;
using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    [Serializable]
    public sealed class Sp01SequenceSegment
    {
        public string cam = "A";
        /// <summary>段内起点（秒）；0 = 从该镜头轨迹开头。</summary>
        public float start = 0f;
        /// <summary>段内终点（秒）；<=0 = 一直到轨迹结尾。</summary>
        public float end = 0f;
        /// <summary>用这台相机的第几条 Take（0 = 最新一条，1 = 上一条……）；换 Take 不覆盖历史记录。</summary>
        public int take = 0;
    }

    [Serializable]
    public sealed class Sp01SequenceDto
    {
        public List<Sp01SequenceSegment> segments = new List<Sp01SequenceSegment>();
        /// <summary>旧格式（只有机位、没有裁剪）；segments 为空时按它重建，保证旧档能读。</summary>
        public List<string> shots = new List<string>();
    }

    public static class Sp01Sequence
    {
        public const int MaxShots = 8;
        public const float TrimStep = 2f;

        /// <summary>读当前项目的序列；没有就返回空序列（不写盘）。</summary>
        public static Sp01SequenceDto Load()
        {
            Sp01SequenceDto seq = null;
            if (ProjectDocumentStore.TryLoad(out var doc) && !string.IsNullOrEmpty(doc.sequenceJson))
            {
                try { seq = JsonUtility.FromJson<Sp01SequenceDto>(doc.sequenceJson); }
                catch { seq = null; }
            }
            if (seq == null) seq = new Sp01SequenceDto();
            if (seq.segments == null) seq.segments = new List<Sp01SequenceSegment>();
            if (seq.shots == null) seq.shots = new List<string>();
            if (seq.segments.Count == 0 && seq.shots.Count > 0)
            {
                for (int i = 0; i < seq.shots.Count; i++)
                    seq.segments.Add(new Sp01SequenceSegment { cam = seq.shots[i], start = 0f, end = 0f });
                seq.shots.Clear();
            }
            return seq;
        }

        static void Save(Sp01SequenceDto seq)
        {
            if (Sp01Projects.Home) return;
            var doc = ProjectDocumentStore.LoadOrCreate();
            doc.sequenceJson = JsonUtility.ToJson(seq);
            ProjectDocumentStore.Save(doc);
        }

        /// <summary>加一段。full 是该机位轨迹全长（秒），写进 end 之后「裁末段」才有东西可裁。</summary>
        public static string Add(string cam, float full)
        {
            var seq = Load();
            if (seq.segments.Count >= MaxShots) return "序列已满 " + MaxShots + " 段，先删掉一段再排";
            seq.segments.Add(new Sp01SequenceSegment { cam = cam, start = 0f, end = full > 0.1f ? full : 0f });
            Save(seq);
            return Describe(seq);
        }

        public static string RemoveLast()
        {
            var seq = Load();
            if (seq.segments.Count == 0) return "序列为空";
            seq.segments.RemoveAt(seq.segments.Count - 1);
            Save(seq);
            return Describe(seq);
        }

        /// <summary>把最后一段的终点往回裁 TrimStep 秒；已经很短就停在 1 秒。</summary>
        public static string TrimLast()
        {
            var seq = Load();
            if (seq.segments.Count == 0) return "序列为空";
            var seg = seq.segments[seq.segments.Count - 1];
            if (seg.end <= 0f) return "序列：末段是整条（旧格式），删掉重加才能裁";
            float next = seg.end - TrimStep;
            if (next < 1f)
            {
                if (seg.end <= 1f) return "序列：末段已是最短 1.0 秒";
                seg.end = 1f;
                Save(seq);
                return "序列：末段已裁到最短 1.0 秒";
            }
            seg.end = next;
            Save(seq);
            return Describe(seq);
        }

        /// <summary>把末段往前挪一位：顺序只能靠「删了重加」时，导演没法改镜头排列。</summary>
        public static string MoveLastUp()
        {
            var seq = Load();
            int n = seq.segments.Count;
            if (n < 2) return "序列：至少两段才能上移";
            var last = seq.segments[n - 1];
            seq.segments[n - 1] = seq.segments[n - 2];
            seq.segments[n - 2] = last;
            Save(seq);
            return Describe(seq);
        }

        /// <summary>把首段往后挪一位。与「上移末段」一起，三段以内可以排出任意顺序。</summary>
        public static string MoveFirstDown()
        {
            var seq = Load();
            if (seq.segments.Count < 2) return "序列：至少两段才能下移";
            var first = seq.segments[0];
            seq.segments[0] = seq.segments[1];
            seq.segments[1] = first;
            Save(seq);
            return Describe(seq);
        }

        /// <summary>把末段的起点往后裁 TrimStep 秒；与裁末段一样最短留 1 秒。</summary>
        public static string TrimLastStart()
        {
            var seq = Load();
            if (seq.segments.Count == 0) return "序列为空";
            var seg = seq.segments[seq.segments.Count - 1];
            if (seg.end <= 0f) return "序列：末段是整条（旧格式），删掉重加才能裁";
            float next = seg.start + TrimStep;
            float max = seg.end - 1f;
            if (next >= max)
            {
                if (seg.start >= max) return "序列：末段已是最短 1.0 秒";
                seg.start = Mathf.Max(0f, max);
                Save(seq);
                return "序列：末段已裁到最短 1.0 秒";
            }
            seg.start = next;
            Save(seq);
            return Describe(seq);
        }

        /// <summary>末段换一条 Take：在「最新一条」与更早的记录之间循环，历史记录不被覆盖。</summary>
        public static string CycleLastTake(int takeCount)
        {
            var seq = Load();
            if (seq.segments.Count == 0) return "序列为空";
            var seg = seq.segments[seq.segments.Count - 1];
            int n = Mathf.Max(1, takeCount);
            seg.take = (seg.take + 1) % n;
            Save(seq);
            return Describe(seq);
        }

        /// <summary>0.2.4：某机位当前明确选中的 Take 序号（0=最新，1=上一条……）；没有显式选择时返回 0。</summary>
        public static int SelectedTakeFor(string cam)
        {
            var seq = Load();
            for (int i = seq.segments.Count - 1; i >= 0; i--)
                if (seq.segments[i] != null && seq.segments[i].cam == cam) return Mathf.Max(0, seq.segments[i].take);
            return 0;
        }

        /// <summary>0.2.4：显式指定某机位选中的 Take（只改选择，不删除/不覆盖任何历史 revision）。</summary>
        public static string SetSelectedTake(string cam, int take)
        {
            var seq = Load();
            for (int i = seq.segments.Count - 1; i >= 0; i--)
            {
                if (seq.segments[i] == null || seq.segments[i].cam != cam) continue;
                seq.segments[i].take = Mathf.Max(0, take);
                Save(seq);
                return Describe(seq);
            }
            return "序列：该机位尚未入列";
        }

        public static string Clear()
        {
            var seq = Load();
            seq.segments.Clear();
            seq.shots.Clear();
            Save(seq);
            return Describe(seq);
        }

        public static string Describe() => Describe(Load());

        static string Describe(Sp01SequenceDto seq)
        {
            if (seq == null || seq.segments == null || seq.segments.Count == 0)
                return "序列为空 · 点「＋A 机 / ＋B 机」排镜头";
            var sb = new System.Text.StringBuilder("序列：");
            for (int i = 0; i < seq.segments.Count; i++)
            {
                if (i > 0) sb.Append(" → ");
                var s = seq.segments[i];
                sb.Append(CamLabel(s.cam));
                if (s.take > 0) sb.Append("·T").Append(s.take + 1);
                if (s.start > 0f || s.end > 0f)
                    sb.Append('(').Append(s.start.ToString("F0")).Append('-')
                      .Append(s.end > 0f ? s.end.ToString("F0") : "尾").Append(')');
            }
            sb.Append(" · ").Append(seq.segments.Count).Append(" 段");
            return sb.ToString();
        }

        /// <summary>序列文本里给用户看的机位名：A/B 直出，素材库拖出来的相机用它的物件名（实体 ID 是一串哈希）。</summary>
        static string CamLabel(string cam)
        {
            if (cam == "A" || cam == "B") return cam;
            var c = Sp01ShotRig.FindCameraItem(cam);
            return c != null ? c.name : cam;
        }
    }
}
