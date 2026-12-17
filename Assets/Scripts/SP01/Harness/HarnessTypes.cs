// ShotField Harness 契约类型与枚举（对齐 Tools/Harness/contract.v01.json，协议 sf.draft.1）。
// 模型仅产出 HarnessIntent；所有信封、权限、版本号与回执由宿主独占签发。

using System;
using System.Collections.Generic;

namespace ShotField.SP01.Harness
{
    public enum HarnessMode { Auto, Assist, Director }
    public enum HarnessRisk { L0, L1, L2, L3 }

    public enum HarnessErrorCode
    {
        INVALID,
        DENIED,
        APPROVAL_REQUIRED,
        STALE,
        KEY_CONFLICT,
        LOCKED,
        NOT_FOUND,
        BUSY,
        CANCELLED,
        TIMEOUT,
        UNSUPPORTED,
        VERIFY_FAILED,
        PARTIAL_SAVE,
        RECOVERY_REQUIRED
    }

    public static class HarnessToolNames
    {
        public const string SceneRead = "scene.read";
        public const string ObjectSpawn = "object.spawn";
        public const string ObjectMove = "object.move";
        public const string ActorSetRoute = "actor.set_route";
        public const string CameraSetTrajectory = "camera.set_trajectory";
        public const string ProjectSave = "project.save";
        public const string QaVerify = "qa.verify";

        public static bool IsKnown(string tool) => tool == SceneRead || tool == ObjectSpawn
            || tool == ObjectMove || tool == ActorSetRoute || tool == CameraSetTrajectory
            || tool == ProjectSave || tool == QaVerify;

        public static HarnessRisk RiskOf(string tool)
        {
            switch (tool)
            {
                case SceneRead: return HarnessRisk.L0;
                case QaVerify: return HarnessRisk.L1;
                case ProjectSave: return HarnessRisk.L3;
                default: return HarnessRisk.L2;
            }
        }
    }

    [Serializable]
    public sealed class Point3Dto
    {
        public float x;
        public float y;
        public float z;
    }

    [Serializable]
    public sealed class TrajKeyDto
    {
        public float seconds;
        public Point3Dto position = new Point3Dto();
        public float yawDeg;
        public float pitchDeg;
        public float fovDeg = 52f;
    }

    [Serializable]
    public sealed class EntitySummaryDto
    {
        public string entityId = "";
        public string kind = "";
        public string title = "";
        public string assetId = "";
        public bool locked;
        public Point3Dto position = new Point3Dto();
        public float yawDeg;
    }

    [Serializable]
    public sealed class RouteSummaryDto
    {
        public string actorId = "";
        public Point3Dto from = new Point3Dto();
        public Point3Dto to = new Point3Dto();
    }

    [Serializable]
    public sealed class TrackSummaryDto
    {
        public string camera = "";
        public bool locked;
        public string lookTargetId;
        public bool CanReplaceFromSummary { get; set; }
        public List<TrajKeyDto> keys = new List<TrajKeyDto>();
    }

    [Serializable]
    public sealed class SceneReadDataDto
    {
        public int total;
        public int offset;
        public List<EntitySummaryDto> entities = new List<EntitySummaryDto>();
        public List<RouteSummaryDto> routes = new List<RouteSummaryDto>();
        public List<TrackSummaryDto> tracks = new List<TrackSummaryDto>();
    }

    [Serializable]
    public sealed class SaveDataDto
    {
        public string snapshotId = "";
        public List<string> savedCameras = new List<string>();
    }

    [Serializable]
    public sealed class QaDataDto
    {
        public string camera = "B";
        public int passed;
        public int failed;
        public int pending;
    }

    [Serializable]
    public sealed class HarnessErrorDto
    {
        public string tool = "";
        public string code = "INVALID";
        public bool retryable;
        public string message = "";
    }

    [Serializable]
    public sealed class HarnessIntent
    {
        public string tool = "";
        public int offset;
        public string assetId = "";
        public string title = "";
        public string entityId = "";
        public string actorId = "";
        public string camera = "";
        public Point3Dto position;
        public Point3Dto from;
        public Point3Dto to;
        public float yawDeg;
        public List<TrajKeyDto> keys;
    }

    [Serializable]
    public sealed class HarnessRequest
    {
        public string protocol = "sf.draft.1";
        public string projectId = "";
        public string taskId = "";
        public string requestId = "";
        public string baseVersion = "";
        public HarnessIntent intent;
    }

    public sealed class HarnessReceipt
    {
        public string protocol = "sf.draft.1";
        public string projectId = "";
        public string taskId = "";
        public string requestId = "";
        public string baseVersion = "";
        public bool ok;
        public string observedVersion = "";
        public object resultData;
        public HarnessErrorDto error;
    }

    public sealed class ApprovalGrant
    {
        public string projectId = "";
        public string baseVersion = "";
        public string intentDigest = "";
        public int remainingUses = 1;
        public long expiresUtcTicks;
        public bool issuedByHuman;
    }
}
