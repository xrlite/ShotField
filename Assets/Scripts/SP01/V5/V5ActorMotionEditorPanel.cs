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

        Transform tools, edit, wing, thumb, pass;
        TextMeshPro lockText, speedText, edgeText, grabText, handText;
        Sp01ChipState recordState, lockState;
        bool trimming, trimEnd, advanced, placed;
        int hand, cutFrames;
        const float TrackRadius = .134f;

        public void Build(V5StudioShellBridge owner)
        {
            shell = owner;
            recorder = gameObject.AddComponent<V5ActorPerformanceRecorder>();
            root = V5SpatialKit.CreateCard(transform, "V5Production", "", new Vector2(.50f,.44f),
                V5SpatialKit.CardDark, false);
            Transform Button(Transform group, string command, string caption, float x, float y, float width, float h=.06f)
                => V5SpatialKit.AddChip(group, command, new Vector3(x,y,-.006f), new Vector2(width,h),
                    caption, "ACT_V5_" + command, false, false, h*500f);
            TextMeshPro Label(Transform group, string key, string text, float x, float y, float width, float h, Color color)
                => V5SpatialKit.LabelOf(V5SpatialKit.AddLabel(group,key,text,width,h,28f,color,
                    TextAlignmentOptions.Center,x,y));
            TextMeshPro Action(string id, string caption, string icon, float x, out Sp01ChipState state)
            {
                var chip = Button(root,id,"",x,.079f,.084f,.084f);
                state = chip.GetComponent<Sp01ChipState>();
                V5SpatialKit.Icon(chip,icon,0,0,.047f);
                return Label(root,icon,caption,x,.015f,.133f,.035f,Color.white);
            }
            Button(root,"ACT_PREV","<",-.198f,.171f,.064f);
            info = Label(root,"Actor","演员",-.036f,.171f,.236f,.052f,Color.white);
            Button(root,"ACT_NEXT",">",.119f,.171f,.064f);
            Button(root,"ACT_CLOSE","收起",.197f,.171f,.07f);
            record = Action("ACT_REC","录制","record",-.155f,out recordState);
            Action("ACT_PLAY","回放","play",0,out _);
            lockText = Action("ACT_LOCK","锁轨","lock",.155f,out lockState);

            edit = new GameObject("Trim").transform;
            edit.SetParent(root,false);
            Button(edit,"ACT_TOOLS","精修",-.169f,-.047f,.117f);
            Button(edit,"ACT_SLOW","-",-.054f,-.047f,.078f);
            speedText = Label(edit,"Rate","1.0×",.065f,-.047f,.126f,.046f,Color.white);
            Button(edit,"ACT_FAST","+",.184f,-.047f,.078f);
            edgeText = V5SpatialKit.LabelOf(Button(edit,"ACT_EDGE","裁开头",-.169f,-.12f,.117f));
            var rail = Button(edit,"ACT_TRIM","",.065f,-.12f,.306f);
            rail.gameObject.AddComponent<Sp01ControlDrag>().Bind(rail,OnTrim);
            var line = V5SpatialKit.CreateCard(rail,"Rail","",new Vector2(TrackRadius*2,.006f),V5SpatialKit.Muted,false,3);
            line.localPosition = Vector3.back*.012f;
            thumb = V5SpatialKit.CreateCard(rail,"Thumb","",new Vector2(.025f,.025f),V5SpatialKit.GoldSoft,false,13);
            tools = new GameObject("Refine").transform;
            tools.SetParent(root,false);
            Button(tools,"ACT_TOOLS","返回",-.155f,-.047f,.137f);
            Button(tools,"ACT_SMOOTH","去抖",0,-.047f,.137f);
            Button(tools,"ACT_RESET","还原原稿",.155f,-.047f,.137f);
            handText = V5SpatialKit.LabelOf(Button(tools,"PROP_HAND","右手拿",-.155f,-.12f,.137f));
            Button(tools,"PROP_UNDO","撤回持物",0,-.12f,.137f);
            Button(tools,"ACT_ANIM","导出动作",.155f,-.12f,.137f);
            status = Label(root,"Note","",0,-.184f,.467f,.044f,V5SpatialKit.GoldSoft);
            wing = V5SpatialKit.CreateCard(transform,"AtProp","",new Vector2(.293f,.088f),V5SpatialKit.CardDark,false);
            grabText = V5SpatialKit.LabelOf(Button(wing,"PROP_TOGGLE","拿起",-.069f,0,.126f));
            pass = Button(wing,"PROP_PASS","传给",.069f,0,.126f);
            V5SpatialKit.EnsureDeviceRegistered(root.gameObject);
            V5SpatialKit.EnsureDeviceRegistered(wing.gameObject);
            Close();
        }

        void UpdateControls()
        {
            bool locked = actor && recorder.IsLocked(actor.Id);
            var take = actor ? recorder.Take(actor.Id) : null;
            record.text = recorder.Recording ? "停录" : "录制";
            recordState.tint = recorder.Recording ? ShotField.RuntimeUI.SpatialUiKit.Recording : (Color?)null;
            lockText.text = locked ? "解锁" : "锁轨";
            lockState.selected = locked;
            info.text = actor ? actor.name : "未选演员";
            speedText.text = (actor ? recorder.Speed(actor.Id) : 1).ToString("0.0#") + "×";
            edgeText.text = trimEnd ? "裁结尾" : "裁开头";
            handText.text = hand == 0 ? "右手拿" : hand == 1 ? "左手拿" : "握力拿";
            thumb.localPosition = new Vector3(trimEnd ? TrackRadius : -TrackRadius,0,-.019f);
            tools.gameObject.SetActive(advanced && !recorder.Recording);
            edit.gameObject.SetActive(!advanced && !recorder.Recording);
            if (!recorder.Recording && take != null && !watching)
                info.text += $" · {take.duration:0.0}s";
        }

        void OnTrim(UnityEngine.InputSystem.TouchPhase phase, Vector3 local)
        {
            if (!IsOpen || !actor || recorder.Recording) return;
            if (phase == UnityEngine.InputSystem.TouchPhase.Canceled)
            {
                trimming = false; UpdateControls(); status.text = "已取消裁剪"; return;
            }
            var take = recorder.Take(actor.Id);
            int count = take?.performanceFrames?.Count ?? 0;
            if (count < 3 || recorder.IsLocked(actor.Id)) { status.text = "请先录制并解锁表演"; return; }
            float t = Mathf.InverseLerp(-TrackRadius,TrackRadius,local.x);
            cutFrames = Mathf.RoundToInt((trimEnd ? 1-t : t)*(count-2));
            thumb.localPosition = new Vector3(Mathf.Lerp(-TrackRadius,TrackRadius,t),0,-.019f);
            status.text = (trimEnd ? "片尾" : "片头") + $" · 松手裁掉 {cutFrames} 帧";
            trimming = phase != UnityEngine.InputSystem.TouchPhase.Ended;
            if (trimming) return;
            if (cutFrames > 0) HandleCommand("ACT_V5_ACT_TRIM");
            else { status.text = "保留全部帧"; UpdateControls(); }
            cutFrames = 0;
        }

        public void ResetProject()
        {
            Close();
            prop = null;
            actor = null;
            hand = 0; trimEnd = false;
            recorder.ResetProject();
            if (!Sp01Projects.Home) Production.LoadProject();
        }

        public void Close()
        {
            IsOpen = trimming = placed = advanced = false;
            root.gameObject.SetActive(false);
            wing.gameObject.SetActive(false);
        }
        public void SetVisible(bool visible, bool onSite)
        {
            if (inside != onSite || !visible) { placed = false; trimming = false; }
            allowed = visible;
            inside = onSite;
            root.gameObject.SetActive(visible && IsOpen);
            if (!visible || !IsOpen) wing.gameObject.SetActive(false);
        }

        public void ResetAnchor()
        {
            placed = false;
            trimming = false;
            if (!allowed || !IsOpen || root == null) return;
            var cam = UnityEngine.Camera.main;
            if (!cam) return;
            var eye = (Application.isMobilePlatform ? V5SpatialKit.Head(cam) : cam.transform) ?? cam.transform;
            PlaceRoot(eye, true);
        }

        void PlaceRoot(Transform eye, bool force)
        {
            var axis = Quaternion.AngleAxis(inside ? 20 : -24, eye.up) * eye.forward;
            var pos = eye.position + axis * (inside ? 1.12f : 1.28f) - eye.up * .015f;
            if (Application.isMobilePlatform) pos = Sp01UiAnchor.Clamp(pos, .10f);
            if (force || (!trimming && (!placed || Vector3.Distance(pos, root.position) > .21f)))
            {
                root.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - eye.position, eye.up));
                placed = true;
            }
        }

        void LateUpdate()
        {
            if (!allowed || !IsOpen || !UnityEngine.Camera.main) return;
            var cam = UnityEngine.Camera.main;
            var eye = (Application.isMobilePlatform ? V5SpatialKit.Head(cam) : cam.transform) ?? cam.transform;
            // Keep the card stationary during reach. Re-anchor only after a large head turn.
            PlaceRoot(eye, false);
            bool show = prop && prop.isActiveAndEnabled && actor;
            wing.gameObject.SetActive(show);
            if (show)
            {
                var local = eye.InverseTransformPoint(prop.transform.position);
                var dx = Mathf.Clamp((inside ? -1 : 1)*local.x,.18f,.46f);
                var p = eye.position + eye.forward * 1.02f + eye.right * (inside ? -dx : dx)
                    + eye.up * Mathf.Clamp(local.y+.10f,-.19f,.19f);
                if (Application.isMobilePlatform) p = Sp01UiAnchor.Clamp(p,.10f);
                if (Vector3.Distance(p,wing.position) > .09f)
                    wing.SetPositionAndRotation(p,Quaternion.LookRotation(p-eye.position,eye.up));
                grabText.text = prop.Holder ? "放下" : "拿起";
                pass.GetComponent<Sp01ChipState>().disabled = !prop.Holder;
            }
            if (watching && actor && status.text != actor.Status) status.text = actor.Status;
        }

        public void RememberSelection(Sp01Piece piece)
        {
            if (!piece || recorder.Recording) return;
            var entity = Sp01EntityRegistry.Resolve(piece.pieceId);
            if (entity?.kind == Sp01EntityKind.Actor)
            {
                actor = V5CharacterSwapper.Bind(entity.Anchor, entity.id);
                if (prop && prop.Holder != actor) prop = null;
            }
            else prop = V5PhysicalPropInteract.For(piece);
        }

        void Select()
        {
            RememberSelection(shell.SelectedPiece);
            if (!actor || !actor.isActiveAndEnabled) actor = Next(null);
        }

        static V5CharacterSwapper Next(V5CharacterSwapper current, int step = 1)
        {
            var cast = Sp01EntityRegistry.All.Where(e => e.kind == Sp01EntityKind.Actor && e.Anchor &&
                e.Anchor.gameObject.activeInHierarchy).OrderBy(e => e.id, StringComparer.Ordinal).ToList();
            if (cast.Count == 0) return null;
            int i = current ? cast.FindIndex(e => e.id == current.Id) : -1;
            var next = cast[(i+step+cast.Count) % cast.Count];
            return V5CharacterSwapper.Bind(next.Anchor,next.id);
        }

        public string HandleCommand(string command)
        {
            try
            {
                string key = command.Substring("ACT_V5_".Length);
                watching = false;
                if (key == "ACT_CLOSE" && recorder.Recording) return status.text = "请先停录表演";
                if (key == "ACT_CLOSE") { Close(); return "已收起片场工具"; }
                if (key.StartsWith("ASPECT_") || key == "ACT_NOTE" || key == "ACT_DELIVER" || key == "ACT_ANIM")
                {
                    if (!actor && key != "ACT_NOTE" && !key.StartsWith("ASPECT_")) Select();
                    return status.text = Run(key);
                }
                if (!IsOpen || key == "ACT_EDIT")
                {
                    Select();
                    shell.NotifyOverlayOpened("motion");
                    IsOpen = true;
                }
                string result = Run(key);
                UpdateControls();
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
            if (key == "ACT_NEXT" || key == "ACT_PREV") actor = Next(actor,key == "ACT_NEXT" ? 1 : -1);
            if (!actor) return "请先从素材库加入演员";
            var id = actor.Id;
            switch (key)
            {
                case "ACT_TOOLS": advanced = !advanced; return advanced ? "动作精修 · 原稿可恢复" : "拖动滑块裁剪";
                case "ACT_EDGE": trimEnd = !trimEnd; return trimEnd ? "向左拖动裁片尾" : "向右拖动裁片头";
                case "ACT_FAST": case "ACT_SLOW":
                    int rate = Array.IndexOf(Speeds,recorder.Speed(id)) + (key == "ACT_FAST" ? 1 : -1);
                    if (rate < 0 || rate >= Speeds.Length) return "已到速度边界";
                    return Edit(id, "ACT_RATE" + rate);
                case "ACT_PREV": case "ACT_NEXT": return "当前演员 · " + actor.name;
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
            if (key == "PROP_HAND") { hand = (hand+1)%3; return "拿取方式已切换"; }
            if (key == "PROP_UNDO")
            {
                if (prop && prop.CancelHold()) return "已还原拿取前位置";
                var stage = FindAnyObjectByType<Sp01PropStage>();
                if (!stage) stage = gameObject.AddComponent<Sp01PropStage>();
                return stage && stage.RecallProp() ? "已撤回道具移动" : "没有可撤回的移动";
            }
            if (!prop) return "先选中沙盘道具，再打开片场工具";
            if (key == "PROP_TOGGLE") key = prop.Holder ? "PROP_DROP" :
                hand == 1 ? "PROP_LEFT" : hand == 2 ? "PROP_GRIP" : "PROP_GRAB";
            if (key == "PROP_DROP") { if (!prop.Holder) return "还未持物"; prop.Drop(); return "已松手"; }
            if (key == "PROP_PASS")
            {
                if (!prop.Holder) return "请先拿起道具";
                var next = Next(prop.Holder);
                if (!next || next == prop.Holder || !prop.Handover(next,false)) return "请确认另一位演员右手空闲";
                if (!recorder.Recording) actor = next;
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
            if (key == "ACT_TRIM")
            {
                if (cutFrames <= 0) return "拖动滑块裁剪";
                trim = cutFrames;
                key = trimEnd ? "ACT_OUT" : "ACT_IN";
            }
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
