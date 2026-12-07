using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShotField.Core
{
    public enum StageEnvironmentMode
    {
        EnclosedIndoor = 0,
        OpenOutdoor = 1,
        UnboundedStudio = 2
    }

    public enum StagePresetId
    {
        IndoorLiving = 0,
        OutdoorOpen = 1,
        StudioBlank = 2,
        AnimeStreet = 3,
        XianxiaCloud = 4,
        DeskStationery = 5,
        Custom = 6
    }

    [Serializable]
    public sealed class StageDefinition
    {
        public StagePresetId presetId = StagePresetId.IndoorLiving;
        public string displayName = "室内客厅";
        public string resourcePath = "";
        public StageEnvironmentMode environmentMode = StageEnvironmentMode.EnclosedIndoor;
        public Vector3 walkableSize = new Vector3(6.2f, 2.8f, 4.2f);
        public float softBoundaryRadius = 4.2f;
        public Color skyColor = new Color(0.03f, 0.028f, 0.025f, 1f);
        public string[] tags = Array.Empty<string>();
    }

    /// <summary>
    /// 通用舞台预设目录（室内外/二次元/修仙/文具大蛋/纯白棚）。
    /// 所有预设均只描述舞台语义与边界，不锁死具体家具名。
    /// </summary>
    public static class StagePresetCatalog
    {
        private static readonly StageDefinition[] Presets =
        {
            new StageDefinition
            {
                presetId = StagePresetId.IndoorLiving,
                displayName = "室内客厅",
                resourcePath = "",
                environmentMode = StageEnvironmentMode.EnclosedIndoor,
                walkableSize = new Vector3(6.2f, 2.8f, 4.2f),
                softBoundaryRadius = 4.2f,
                tags = new[] { "indoor", "living", "dialogue" }
            },
            new StageDefinition
            {
                presetId = StagePresetId.OutdoorOpen,
                displayName = "室外空地",
                resourcePath = "DirectorCases/OutdoorOpen",
                environmentMode = StageEnvironmentMode.OpenOutdoor,
                walkableSize = new Vector3(16f, 4f, 14f),
                softBoundaryRadius = 16f,
                skyColor = new Color(0.14f, 0.17f, 0.22f, 1f),
                tags = new[] { "outdoor", "open", "nature" }
            },
            new StageDefinition
            {
                presetId = StagePresetId.StudioBlank,
                displayName = "空白摄影棚",
                resourcePath = "DirectorCases/StudioBlank",
                environmentMode = StageEnvironmentMode.UnboundedStudio,
                walkableSize = new Vector3(12f, 4f, 10f),
                softBoundaryRadius = 14f,
                skyColor = new Color(0.06f, 0.06f, 0.07f, 1f),
                tags = new[] { "studio", "blank", "sandbox" }
            },
            new StageDefinition
            {
                presetId = StagePresetId.AnimeStreet,
                displayName = "二次元街区",
                resourcePath = "DirectorCases/OutdoorOpen",
                environmentMode = StageEnvironmentMode.OpenOutdoor,
                walkableSize = new Vector3(18f, 4f, 14f),
                softBoundaryRadius = 18f,
                skyColor = new Color(0.12f, 0.16f, 0.25f, 1f),
                tags = new[] { "anime", "street", "stylized", "outdoor" }
            },
            new StageDefinition
            {
                presetId = StagePresetId.XianxiaCloud,
                displayName = "修仙云巅",
                resourcePath = "DirectorCases/OutdoorOpen",
                environmentMode = StageEnvironmentMode.OpenOutdoor,
                walkableSize = new Vector3(16f, 4f, 16f),
                softBoundaryRadius = 18f,
                skyColor = new Color(0.16f, 0.20f, 0.26f, 1f),
                tags = new[] { "xianxia", "cloud", "fantasy" }
            },
            new StageDefinition
            {
                presetId = StagePresetId.DeskStationery,
                displayName = "文具大蛋微缩桌",
                resourcePath = "DirectorCases/StudioBlank",
                environmentMode = StageEnvironmentMode.UnboundedStudio,
                walkableSize = new Vector3(10f, 3f, 8f),
                softBoundaryRadius = 12f,
                skyColor = new Color(0.08f, 0.07f, 0.06f, 1f),
                tags = new[] { "stationery", "desk", "miniature", "egg" }
            }
        };

        public static IReadOnlyList<StageDefinition> All => Presets;

        public static StageDefinition Current { get; private set; } = Presets[0];

        public static StageDefinition Find(StagePresetId id)
        {
            for (int i = 0; i < Presets.Length; i++)
                if (Presets[i].presetId == id) return Presets[i];
            return Presets[0];
        }

        public static StageDefinition SetActive(StagePresetId id)
        {
            Current = Find(id);
            return Current;
        }
    }
}
