using System;
using System.Linq;
using ShotField.Core;
using TMPro;
using UnityEngine;
using Production = ShotField.SP01.V5.V5ProductionAspectAndDeliver;

namespace ShotField.SP01.V5
{
    public sealed class V5ActorMotionEditorPanel : MonoBehaviour
    {
        V5StudioShellBridge shell;
        V5ActorPerformanceRecorder recorder;
        V5CharacterSwapper actor;
        V5PhysicalPropInteract prop;
        Transform root;
        TextMeshPro info, status, record;
        bool allowed, inside, watching;
        public bool IsOpen { get; private set; }
        static readonly float[] Speeds = { .5f, .75f, 1f, 1.25f, 1.5f, 2f };

        public void Build(V5StudioShellBridge owner)
        {
            shell = owner;
            recorder = gameObject.AddComponent<V5ActorPerformanceRecorder>();
            root = V5SpatialKit.CreateCard(transform, "V5Production", "", new Vector2(.69f,.64f),
                V5SpatialKit.CardDark, false);
            info = V5SpatialKit.AddLabel(root, "Actor", "", .65f, .044f, 29f, Color.white,
                TextAlignmentOptions.Center, 0, .282f).GetComponentInChildren<TextMeshPro>(true);
            status = V5SpatialKit.AddLabel(root, "Note", "", .65f, .045f, 24f, V5SpatialKit.GoldSoft,
                TextAlignmentOptions.Center, 0, -.28f).GetComponentInChildren<TextMeshPro>(true);
            void Row(int row, string labels, string commands)
            {
                var words = labels.Split('|');
                var ids = commands.Split('|');
                float step = .65f / words.Length;
                for (int i = 0; i < words.Length; i++)
                {
                    float x = (i - (words.Length - 1) * .5f) * step;
                    var chip = V5SpatialKit.AddChip(root, ids[i], new Vector3(x,.226f-row*.056f,-.005f),
                        new Vector2(step-.011f,.043f), words[i], "ACT_V5_" + ids[i], ids[i]=="ACT_REC");
                    if (ids[i]=="ACT_REC") record = V5SpatialKit.LabelOf(chip);
                }
            }
            Row(0,"下一演员|换人物 GLB|换内置人物|锁定/解锁","ACT_NEXT|SWAP_CHAR|SWAP_BUILTIN|ACT_LOCK");
            Row(1,"左手拿|右手拿|握力拿|传给下一位|松手|撤回","PROP_LEFT|PROP_GRAB|PROP_GRIP|PROP_PASS|PROP_DROP|PROP_UNDO");
            Row(2,"录表演|回放|剪开头|剪结尾|去抖|原稿","ACT_REC|ACT_PLAY|ACT_IN|ACT_OUT|ACT_SMOOTH|ACT_RESET");
            Row(3,"0.5×|0.75×|1×|1.25×|1.5×|2×","ACT_RATE0|ACT_RATE1|ACT_RATE2|ACT_RATE3|ACT_RATE4|ACT_RATE5");
            Row(4,"16:9|9:16|2.39:1|4:3|1:1|自定义","ASPECT_WIDE|ASPECT_TALL|ASPECT_FILM|ASPECT_TV|ASPECT_SQUARE|ASPECT_CUSTOM");
            Row(5,"粘贴场次与备注|导出混合交接包|导出动作","ACT_NOTE|ACT_DELIVER|ACT_ANIM");
            Row(6,"设为走位起点|设为走位终点|进入 / 返回片场","ACT_FROM|ACT_TO|ACT_SITE");
            Row(7,"复制格式说明|一键清场|收起","ACT_HELP|CLEAR|ACT_CLOSE");
            V5SpatialKit.EnsureDeviceRegistered(root.gameObject);
            root.gameObject.SetActive(false);
        }

        public void ResetProject()
        {
            Close();
            prop = null;
            actor = null;
            recorder.ResetProject();
            if (!Sp01Projects.Home) Production.LoadProject();
        }

        public void Close() { IsOpen = false; root.gameObject.SetActive(false); }
        public void SetVisible(bool visible, bool onSite)
        {
            allowed = visible;
            inside = onSite;
            root.gameObject.SetActive(visible && IsOpen);
        }

        void LateUpdate()
        {
            if (!allowed || !IsOpen || !UnityEngine.Camera.main) return;
            var eye = V5SpatialKit.Head(UnityEngine.Camera.main) ?? UnityEngine.Camera.main.transform;
            var axis = Quaternion.AngleAxis(inside ? 30 : -18, eye.up) * eye.forward;
            var pos = eye.position + axis * 1.04f - eye.up * .015f;
            if (Application.isMobilePlatform) pos = Sp01UiAnchor.Clamp(pos, .10f);
            root.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - eye.position, eye.up));
            if (watching && actor && status.text != actor.Status) status.text = actor.Status;
        }

        void Select()
        {
            var piece = shell.SelectedPiece;
            if (piece)
            {
                var entity = Sp01EntityRegistry.Resolve(piece.pieceId);
                if (entity?.kind == Sp01EntityKind.Actor) actor = V5CharacterSwapper.Bind(entity.Anchor, entity.id);
                else if (V5PhysicalPropInteract.For(piece) is V5PhysicalPropInteract selected) prop = selected;
            }
            if (!actor || !actor.isActiveAndEnabled) actor = Next(null);
        }

        static V5CharacterSwapper Next(V5CharacterSwapper current)
        {
            var cast = Sp01EntityRegistry.All.Where(e => e.kind == Sp01EntityKind.Actor && e.Anchor &&
                e.Anchor.gameObject.activeInHierarchy).OrderBy(e => e.id, StringComparer.Ordinal).ToList();
            if (cast.Count == 0) return null;
            int i = current ? cast.FindIndex(e => e.id == current.Id) : -1;
            var next = cast[(i+1) % cast.Count];
            return V5CharacterSwapper.Bind(next.Anchor,next.id);
        }

        public string HandleCommand(string command)
        {
            try
            {
                string key = command.Substring("ACT_V5_".Length);
                watching = false;
                if (key == "ACT_CLOSE") { Close(); return "已收起片场工具"; }
                if (!IsOpen || key == "ACT_EDIT")
                {
                    Select();
                    shell.NotifyOverlayOpened("motion");
                    IsOpen = true;
                }
                string result = Run(key);
                record.text = recorder.Recording ? "停录" : "录表演";
                var take = actor ? recorder.Take(actor.Id) : null;
                string label = actor ? V5SpatialKit.Shorten(actor.name, 9) : "未选演员";
                if (take != null) label += $" · {take.duration:0.00}s {recorder.Speed(actor.Id):0.##}×" +
                    (recorder.IsLocked(actor.Id) ? " 已锁" : "");
                info.text = label + "  /  " + Production.Format;
                status.text = result;
                return result;
            }
            catch (Exception ex) { return status.text = "片场操作未完成 · " + ex.GetType().Name; }
        }

        string Run(string key)
        {
            if (key == "ACT_EDIT") return prop ? "当前道具 · " + prop.name : "选中道具再打开，可拿取和传递";
            if (key == "ACT_HELP") return "复制 GLB 路径、宽x高 或 场次|台词|动作，再点对应按钮";
            if (key == "ACT_REC" && recorder.Recording) return recorder.Stop();
            if (key == "ACT_SITE")
            {
                var site = FindAnyObjectByType<Sp01OnSite>();
                if (!site) return "片场未就绪";
                site.Toggle();
                return site.LastNote;
            }
            if (key.StartsWith("PROP_")) return PropCommand(key);
            if (recorder.Recording) return "请先停录表演";
            if (key.StartsWith("ASPECT_"))
                return Production.SetFormat(key switch {
                    "ASPECT_WIDE"=>"16:9", "ASPECT_TALL"=>"9:16", "ASPECT_FILM"=>"2.39:1",
                    "ASPECT_TV"=>"4:3", "ASPECT_SQUARE"=>"1:1", _=>GUIUtility.systemCopyBuffer });
            var bridge = FindAnyObjectByType<Sp01ExportBridge>();
            if (key == "ACT_NOTE") return Production.SaveNote(bridge, GUIUtility.systemCopyBuffer);
            if (key == "ACT_DELIVER") return Production.Deliver(bridge, actor ? recorder.Take(actor.Id) : null);
            if (key == "ACT_NEXT") actor = Next(actor);
            if (!actor) return "请先从素材库加入演员";
            var id = actor.Id;
            switch (key)
            {
                case "ACT_NEXT": return "当前演员 · " + actor.name;
                case "ACT_REC": return recorder.Begin(actor);
                case "ACT_PLAY": return recorder.Preview(actor);
                case "ACT_LOCK": return recorder.ToggleLock(id);
                case "ACT_RESET": return recorder.Revert(id);
                case "ACT_FROM": case "ACT_TO":
                    var perf = FindAnyObjectByType<Sp01Performance>();
                    if (!perf || V5CharacterSwapper.Locked(id)) return "演员不可编辑";
                    perf.SetLead(actor.transform);
                    perf.SetRouteEnd(actor.transform, key == "ACT_TO");
                    Sp01CastPath.Ensure().SaveRoutes();
                    return key == "ACT_TO" ? "已设终点" : "已设起点";
                case "ACT_ANIM":
                    var take = recorder.Take(id);
                    if (!bridge || take == null) return "请先录完表演";
                    string path = System.IO.Path.Combine(bridge.ExportRoot, take.takeId + ".anim");
                    return Sp01AnimClipExporter.WriteAnimationClipYaml(take,path,out var error) ? "动作已导出" : error;
                case "SWAP_CHAR": case "SWAP_BUILTIN":
                    var wi = actor.GetComponent<Sp01WorldItem>();
                    string source = key == "SWAP_CHAR" ? GUIUtility.systemCopyBuffer :
                        wi && wi.Source == "actor" ? "extra" : "actor";
                    var response = V5CharacterSwapper.SwapActorRepresentation(id,source);
                    watching = response.StartsWith("正在载入");
                    return response;
                default: return Edit(id,key);
            }
        }

        string PropCommand(string key)
        {
            if (key == "PROP_UNDO")
            {
                if (prop && prop.CancelHold()) return "已还原拿取前位置";
                var stage = FindAnyObjectByType<Sp01PropStage>();
                if (!stage) stage = gameObject.AddComponent<Sp01PropStage>();
                return stage && stage.RecallProp() ? "已撤回道具移动" : "没有可撤回的移动";
            }
            if (!prop) return "先选中沙盘道具，再打开片场工具";
            if (key == "PROP_DROP") { if (!prop.Holder) return "还未持物"; prop.Drop(); return "已松手"; }
            if (key == "PROP_PASS")
            {
                var next = Next(prop.Holder);
                if (!next || next == prop.Holder || !prop.Handover(next,false)) return "请确认另一位演员右手空闲";
                actor = next;
                return "已传给 " + next.name;
            }
            return prop.Grab(actor,key == "PROP_LEFT",1,key == "PROP_GRIP") ? "已持物" : "检查演员、持物状态和锁定";
        }

        string Edit(string id,string key)
        {
            var take = recorder.Take(id);
            if (take == null || recorder.IsLocked(id)) return "请先录制并解锁表演";
            recorder.Restore();
            var src = take.performanceFrames;
            if (src == null || src.Count < 2) return "没有可编辑的头手帧";
            int trim = Mathf.Clamp(Mathf.RoundToInt(.1f / (src[1].time - src[0].time)),1,src.Count-1);
            int first = key == "ACT_IN" ? trim : 0;
            int end = src.Count - (key == "ACT_OUT" ? trim : 0);
            if (end-first < 2) return "至少保留两帧";
            float speed = recorder.Speed(id);
            float rate = key.StartsWith("ACT_RATE") ? Speeds[key[key.Length-1]-'0'] : speed;
            var clip = new ActorPerformanceClip { actorId = id };
            for (int i = first; i < end; i++)
            {
                var f = src[i];
                if (key == "ACT_SMOOTH" && i > first && i+1 < end)
                {
                    var avg = PerformancePoseFrame.Lerp(src[i-1],src[i+1],.5f);
                    f = PerformancePoseFrame.Lerp(f,avg,.5f);
                    f.rootPosition = src[i].rootPosition;
                    f.rootRotation = src[i].rootRotation;
                }
                f.time = (src[i].time - src[first].time) * speed / rate;
                clip.AddFrame(f);
            }
            return recorder.Save(clip.ToActorTake(),rate);
        }
    }
}
