using System;
using System.Collections.Generic;

namespace ShotField.Core
{
    public partial class AiScriptParser
    {
        private static readonly System.Text.RegularExpressions.Regex SceneHeading = new(
            @"^(?:场\s*[0-9]{1,3}(?:\s|[：:])|第\s*[0-9一二三四五六七八九十]+\s*场|(?:内景|外景)(?:\s|[：:]))");
        private static readonly System.Text.RegularExpressions.Regex DialogueHeading = new(
            @"^([\p{L}]{1,6})(?:（[^）]*）|\([^)]*\))?\s*[：:]");
        private const int SuggestedBeatLimit = 6;

        private static ProposalContractDto TryBuildScreenplayOutline(string rawScript)
        {
            if (string.IsNullOrWhiteSpace(rawScript)) return null;
            var lines = rawScript.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int heading = Array.FindIndex(lines, line => SceneHeading.IsMatch(line.Trim()));
            if (heading < 0 || lines.Length - heading < 5) return null;

            string first = lines[0].Trim();
            string title = first.StartsWith("《") && first.EndsWith("》") ? first.Trim('《', '》') : lines[heading].Trim();
            var contract = new ProposalContractDto { projectTitle = title };
            var paragraphs = new List<string>();
            var speakers = new HashSet<string>();
            for (int i = heading; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                if (SceneHeading.IsMatch(line))
                {
                    contract.scenes.Add(new ProposalSceneDto { title = line });
                    continue;
                }
                paragraphs.Add(line);
                var speaker = DialogueHeading.Match(line);
                if (speaker.Success && speakers.Add(speaker.Groups[1].Value))
                    contract.characters.Add(new ProposalCharacterDto { name = speaker.Groups[1].Value });
            }

            int groupSize = Math.Max(1, (paragraphs.Count + SuggestedBeatLimit - 1) / SuggestedBeatLimit);
            for (int start = 0; start < paragraphs.Count; start += groupSize)
            {
                int count = Math.Min(groupSize, paragraphs.Count - start);
                string summary = string.Join("\n", paragraphs.GetRange(start, count));
                var beat = new ProposalShotDto { shotId = $"S{contract.shots.Count + 1:00}", summary = summary };
                foreach (var character in contract.characters)
                {
                    if (summary.IndexOf(character.name, StringComparison.Ordinal) < 0) continue;
                    beat.characters.Add(character.name);
                    character.shotIds.Add(beat.shotId);
                }
                beat.characterCount = beat.characters.Count;
                contract.shots.Add(beat);
            }
            return contract;
        }


        /// <summary>显式离线文本结构化：仅提取分句与景别建议，不产生在线产物。</summary>
        public ScriptAnalysisResult ParseOfflineStructured(string rawScript)
        {
            if (string.IsNullOrWhiteSpace(rawScript)) return new ScriptAnalysisResult();

            var lines = rawScript.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            string title = lines.Length > 0 ? lines[0].Trim() : "未命名场次";
            var res = new ScriptAnalysisResult
            {
                sceneTitle = title,
                conflictSummary = lines.Length > 1 ? lines[1].Trim() : title
            };
            res.characters.Add("ActorA");

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (lines.Length > 1 && i == 0 && (line.StartsWith("内景") || line.StartsWith("外景"))) continue;
                var clauses = line.Split(new[] { '，', ',', '；', ';' }, StringSplitOptions.RemoveEmptyEntries);
                var subBeats = clauses.Length > 1 ? clauses : new[] { line };
                foreach (var clause in subBeats)
                {
                    string p = clause.Trim();
                    if (string.IsNullOrEmpty(p)) continue;
                    string shotType = p.Contains("信") || p.Contains("特写") ? "CloseUp_PropFocus"
                        : (p.Contains("远") || p.Contains("全景") ? "Wide_Establishing" : "MediumShot_LowAngle");
                    res.beats.Add(new ScriptBeat
                    {
                        character = p.Contains("导演") ? "Director" : "ActorA",
                        action = p,
                        dialogue = string.Empty,
                        suggestedShotType = shotType
                    });
                }
            }
            return res;
        }

        /// <summary>
        /// 显式离线规则模板产物：仅在调用方主动选择离线时返回，source=offline-template，
        /// 不冒充在线 AI 结论；推荐理由必须写明这是兜底估算。
        /// </summary>
        public ProposalContractDto BuildOfflineContract(string rawScript)
        {
            var contract = TryBuildScreenplayOutline(rawScript)
                ?? ProposalContractMapper.MapFromLegacy(ParseOfflineStructured(rawScript), rawScript);
            contract.source = "offline-template";
            contract.recommendedMode = ProposalMode.WalkIn;
            contract.modeRationale = "本地规则提案：依据原文划分排演段落，机位与道具由导演确认。";
            return contract;
        }
    }
}
