using System.Collections.Generic;
using ShotField.Core;
using TMPro;
using UnityEngine;
namespace ShotField.SP01
{
    public sealed partial class Sp01WorldTools : MonoBehaviour
    {
        static readonly string[][] Pages = {
            new[]{"ground 地面","model 建模","bag 提袋","phone 手机","umbrella 雨伞","actor 演员","extra 群演","edit 编辑","back 返回"},
            new[]{"larger 放大","smaller 缩小","turn 旋转","copy 复制","swap 替换","snap 落地","undo 撤销","redo 重做","more 更多"},
            new[]{"next 下一件","hide 移除","save 保存场景","left 向左","right 向右","forward 向前","shot 改镜头","edit 编辑","back 返回"},
            new[]{"block 方块","shop 店铺","bevel 倒角","width 加宽","height 加高","depth 加深","smaller 缩小","edit 编辑","menu 返回"},
            // 4 调机位：位置与朝向分开给键；「更多」进 5。
            new[]{"camin 推近","camout 拉远","camyawl 左转","camyawr 右转","camleft 左移","camright 右移","camup 升高","camdown 降低","cammore 更多"},
            // 5 调机位·更多：俯仰、视场、锁主体、复位、换机位。「回机位」回 4，「返回」回导演工具。
            new[]{"campitchd 俯视","campitchu 仰视","camwide 广角","camtele 长焦","camlock 锁主体","camreset 复位","camswap 换机位","camback 回机位","back 返回"}
        };
        readonly List<System.Action> undo = new(), redo = new();
        readonly List<Transform> keys = new();
        Sp01WorldItem current;
        public Sp01WorldItem Current => current;
        Sp01PointerInput pointer;
        int page = -1;
        bool previousCompact;
        struct Pose
        {
            public Vector3 pos, scale;
            public Quaternion rotation;
            public bool active;
            public string source, title;
            public Pose(Sp01WorldItem obj)
            {
                var t = obj.transform;
                pos = t.localPosition; rotation = t.localRotation; scale = t.localScale;
                active = obj.gameObject.activeSelf; source = obj.Source; title = obj.name;
            }
            public void Apply(Sp01WorldItem obj)
            {
                obj.Use(source);
                obj.name = title;
                obj.transform.SetLocalPositionAndRotation(pos, rotation);
                obj.transform.localScale = scale;
                obj.gameObject.SetActive(active);
            }
        }
        void Awake()
        {
            EditRouter.WorldUndo = () => Step(undo, redo);
            EditRouter.WorldRedo = () => Step(redo, undo);
        }
        void Update()
        {
            // 选中谁就跟谁走，不能只在建景/编辑页才跟：主页面点选一台相机，相机气泡就该出来。
            // 2026-12-14 实测：点相机后气泡不出现（current 停在上一台被销毁的物件上），编辑页也会改错对象。
            // 点的是机位机身这类「非自建物件」时清空：编辑页不该拿上一件自建物件顶包。
            if (!pointer) pointer = FindAnyObjectByType<Sp01PointerInput>();
            if (pointer && pointer.Current) current = pointer.Current.TryGetComponent<Sp01WorldItem>(out var item) ? item : null;
            // 开拍后工具条只剩「停止」：机位页必须跟着收起，否则停拍后停在机位页、找不到开拍键。
            if (page >= 4 && Sp01ToolRail.Recording) SetPage(-1);
        }
        bool Step(List<System.Action> from, List<System.Action> to)
        {
            if (from.Count == 0) return false;
            var action = from[from.Count-1];
            action();
            to.Add(action);
            from.RemoveAt(from.Count-1);
            return true;
        }
        public void Layout(List<Transform> buttons, bool compact)
        {
            if (keys.Count == 0) keys.AddRange(buttons);
            previousCompact = compact;
            if (compact && page >= 0) { page = -1; SyncMode(); }
            Draw();
        }
        void Draw()
        {
            var rig = FindAnyObjectByType<Sp01ShotRig>();
            for (int i=0;i<9;i++)
            {
                string cmd, text;
                if (page < 0)
                {
                    cmd = i == 6 ? "ACT_WORLD_menu" : Sp01ToolRail.Command(i);
                    text = i == 6 ? "建景" : Sp01ToolRail.Caption(i);
                }
                else
                {
                    var parts = Pages[page][i].Split(' ');
                    cmd = parts[0] == "undo" ? "ACT_UNDO" : parts[0] == "shot" ? "ACT_NUDGE" : "ACT_WORLD_" + parts[0];
                    text = parts[1];
                    // 锁主体键显示的是「现在点它会发生什么」：自由朝向时点它锁回去，锁着时点它放开。
                    if (parts[0] == "camlock" && rig != null)
                        text = rig.IsFreeLook(rig.ActiveCamera) ? "锁主体" : "自由朝向";
                }
                keys[i].GetComponent<Sp01Piece>().pieceId = cmd;
                keys[i].GetComponentInChildren<TextMeshPro>(true).text = text;
            }
        }
        public string Run(string op)
        {
            if (Sp01ToolRail.Recording || previousCompact) return "请在沙盘展开工具";
            if (op=="model" || op=="menu" || op=="edit" || op=="more" || op=="back")
            {
                SetPage(op=="model"?3:op=="menu"?0:op=="edit"?1:op=="more"?2:-1);
                return page<0?"导演工具":page==0?"添加到沙盘":current ? "编辑 · "+current.name : "选中场景中的自建对象";
            }
            // 调机位：每按一次改当前机位一格，写回同一条轨迹（可撤销）。两页之间只换页，不动业务。
            if (op.StartsWith("cam")) return CameraOp(op);
            if (op=="redo") return EditRouter.Redo()?"已重做":"没有可重做的操作";
            if (op=="save") return Save()?"场景已保存":"保存失败，请重试";
            var all = FindObjectsByType<Sp01WorldItem>();
            if (op=="next")
            {
                if (all.Length==0) return "请先添加对象";
                System.Array.Sort(all,(a,b)=>string.CompareOrdinal(a.Id,b.Id));
                current=all[(System.Array.IndexOf(all,current)+1)%all.Length];
                return "选中 · "+current.name;
            }
            bool copy = op=="copy";
            var add = System.Array.Find(op=="block"||op=="shop"?Pages[3]:Pages[0], x=>x.StartsWith(op+" "));
            bool create = copy || add!=null;
            if ((copy || !create) && (!current || !current.gameObject.activeSelf)) return "请先选择自建对象";
            if (create)
            {
                string src = copy ? current.Source : op;
                string kind = src=="actor" || src=="extra" ? "actor" : "prop";
                string title = (copy?current.name.Split('·')[0]:add.Split(' ')[1])+"·"+(all.Length+1);
                var obj = Sp01WorldItem.Spawn(src,"user."+kind+"."+System.Guid.NewGuid().ToString("N"),title);
                if (!obj) return "资源暂不可用，原场景已保留";
                if (copy)
                {
                    var old = current.transform;
                    obj.transform.SetLocalPositionAndRotation(old.localPosition+Vector3.right*.15f,old.localRotation);
                    obj.transform.localScale=old.localScale;
                }
                else Sp01WorldPlacement.Place(obj,all);
                current=obj;
            }
            var target=current;
            var before=new Pose(target);
            if (create) before.active=false;
            var t=target.transform;
            switch(op)
            {
                case "bevel":
                    if (target.Source!="block" && target.Source!="block1" && target.Source!="block2") return "请先添加或选中方块";
                    target.Use(target.Source=="block"?"block1":target.Source=="block1"?"block2":"block"); break;
                case "width": case "height": case "depth":
                    if (!target.Source.StartsWith("block")) return "请先选中方块";
                    t.localScale+=.1f*(op=="width"?Vector3.right:op=="height"?Vector3.up:Vector3.forward); break;
                case "hide": target.gameObject.SetActive(false); break;
                case "turn": t.Rotate(Vector3.up,15f); break;
                case "larger": t.localScale*=1.1f; break;
                case "smaller": t.localScale/=1.1f; break;
                case "left": t.localPosition+=Vector3.left*.05f; break;
                case "right": t.localPosition+=Vector3.right*.05f; break;
                case "forward": t.localPosition+=Vector3.forward*.05f; break;
                case "snap": Sp01WorldPlacement.Land(target,all); break;
                case "swap":
                    string next=target.Actor?(target.Source=="actor"?"extra":"actor"):(target.Source=="bag"?"phone":"bag");
                    if (!target.Use(next)) return "替换失败，原物件已保留";
                    target.name=(next=="bag"?"提袋":next=="phone"?"手机":next=="extra"?"群演":"演员")+"·"+target.Id.Substring(target.Id.Length-4);
                    break;
                default: if (!create) return "请选择操作"; break;
            }
            if (copy || op=="swap") Sp01WorldPlacement.MakeRoom(target,all);
            if (target.gameObject.activeSelf) Sp01WorldPlacement.Land(target,all);
            var saved=Save();
            undo.Add(()=>{
                if (!target) return;
                var reverse = new Pose(target);
                before.Apply(target);
                before=reverse;
                current=target;
                Save();
            });
            if (undo.Count>EditHistory.Capacity) undo.RemoveAt(0);
            redo.Clear();
            EditHistory.Push(EditKind.World);
            return target.name+(saved?" · 已保存":" · 保存失败");
        }
        /// <summary>素材库入口：按统一目录 id 生成一个可编辑实体，走与命令页同一套摆位、存档与撤销。</summary>
        public string SpawnFromCatalog(string catalogId)
        {
            var e = Sp01AssetCatalog.Find(catalogId);
            if (e == null) return "素材库：找不到 " + catalogId;
            var all = FindObjectsByType<Sp01WorldItem>();
            string source = e.sourceKind == "prefab" ? e.id : e.sourceKey;
            string kind = e.rigged || e.group == "人物" || e.category == "演员" || e.category == "人物" ? "actor" : "prop";
            var obj = Sp01WorldItem.Spawn(source, "user." + kind + "." + System.Guid.NewGuid().ToString("N"),
                                           e.displayName + "·" + (all.Length + 1));
            if (!obj) return "素材库：" + e.displayName + " 暂不可用，原场景已保留";
            Sp01WorldPlacement.Place(obj, all);
            current = obj;
            var before = new Pose(obj); before.active = false;
            undo.Add(() => { if (!obj) return; var reverse = new Pose(obj); before.Apply(obj); before = reverse; current = obj; Save(); });
            if (undo.Count > EditHistory.Capacity) undo.RemoveAt(0);
            redo.Clear();
            EditHistory.Push(EditKind.World);
            return obj.name + (Save() ? " · 已保存" : " · 保存失败");
        }
        static bool Save()
        {
            try { return !string.IsNullOrEmpty(Sp01ProjectDocument.SaveFromScene()); }
            catch(System.Exception ex) { Debug.LogException(ex); return false; }
        }

        // ---- 调机位页（4 / 5）----
        // 为什么给这条入口：机位是导演手里的机器，不是场景里的一个物件。
        // 2026-12-15 模拟器实测：设备上沙盘里点不中摄影机、工具条里也没有相机工具，
        // 「调整机位」在正式用户界面上根本找不到入口。点「机位A / 机位B」→ 切到那台机 →
        // 工具条九键变成调机位键 → 监视器同时显示这台机的画面。
        // 页与工作台模式绑定：进机位页 = 开监视器 + 收页眉（页眉的素材库/提案在取景时用不上，
        // 留着只会和监视器抢位置）；离开机位页一律还原。

        void SetPage(int p)
        {
            page = p;
            SyncMode();
            Draw();
        }

        /// <summary>机位页与工作台模式同步：进机位页开监视器、收页眉；离开就还原。</summary>
        void SyncMode()
        {
            var host = GetComponent<Sp01WorkspaceHost>();
            if (host == null) return;
            if (page >= 4) host.SetMode(Sp01WorkspaceHost.Mode.Camera);
            else if (host.Current == Sp01WorkspaceHost.Mode.Camera) host.SetMode(Sp01WorkspaceHost.Mode.Scene);
        }

        /// <summary>进「调机位」页。返回 false = 当前不该进（拍摄中、手腕收起、剪辑台开着、回看或出片中）。</summary>
        public bool OpenCameraPage()
        {
            if (Sp01ToolRail.Recording || previousCompact || Sp01Projects.Home) return false;
            if (Sp01Session.Replaying || Sp01ExportBridge.FilmBusy || Sp01CaptureIsolation.Suppressed) return false;
            var desk = FindAnyObjectByType<Sp01EditDesk>();
            if (desk != null && desk.IsOpen) return false;
            SetPage(4);
            return true;
        }

        /// <summary>调机位键分派：换页只换页，其余每按一次改当前机位一格（走导演链，可撤销）。</summary>
        string CameraOp(string op)
        {
            if (op == "cammore") { SetPage(5); return "调机位 · 更多（" + CamName() + "）"; }
            if (op == "camback") { SetPage(4); return "调机位（" + CamName() + "）"; }
            var director = FindAnyObjectByType<Sp01TakeDirector>();
            string note = director != null ? director.Adjust(op.Substring(3)) : "调机位：未就绪";
            Draw();   // 「锁主体 / 自由朝向」的标签要跟着状态翻
            return note;
        }

        static string CamName()
        {
            var rig = FindAnyObjectByType<Sp01ShotRig>();
            return "机位" + (rig != null ? rig.ActiveCamera : "A");
        }
    }
}