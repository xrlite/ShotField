using ShotField.RuntimeUI;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01CastBubble
    {
        // 设备端：世界空间 Canvas 的 Image 在设备上不一定同步出网格（2026-12-14 实测卡片只有文字），
        // 气泡改用方块 + 原生文字，三枚键的 pieceId 与 Editor 完全一致，点击链路不变。
        const float kPx = 0.00075f;

        void BuildDevice()
        {
            var go = new GameObject("ActorBubble", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            _root = (RectTransform)go.transform;
            Sp01RailGfx.Plate("Bg", _root, new Vector2(344f * kPx, 200f * kPx), SpatialUiKit.Window, 0.004f, SpatialUiKit.CornerWindow);
            DeviceLabel("Title", "主演 · 近场", new Vector2(-102f, 64f), new Vector2(120f, 26f));
            DeviceLabel("Sub", (_actor != null ? _actor.name : "主演") + " · 走位 15%", new Vector2(-86f, 42f), new Vector2(150f, 20f));
            for (int i = 0; i < 3; i++)
                Sp01RailGfx.Chip(_root, "Chip_" + kIds[i], new Vector3((-104f + i * 104f) * kPx, -42f * kPx, 0f),
                    new Vector2(96f * kPx, 56f * kPx), kVerbs[i], kIds[i],
                    Sp01RailGfx.Role.Control, Sp01RailGfx.Emphasis.Secondary);
            SetUiLayer(go);
            _root.gameObject.SetActive(false);
            Bill();
        }

        void DeviceLabel(string name, string text, Vector2 pos, Vector2 box)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(_root, false);
            holder.transform.localPosition = new Vector3(pos.x * kPx, pos.y * kPx, 0f);
            Sp01RailGfx.Label(holder.transform, text, box.x * kPx, box.y * kPx, Sp01RailGfx.Role.Caption);
        }

        void EnsureCastSelectable()
        {
            var root = _actor != null && _actor.parent != null ? _actor.parent : _actor;
            for (int i = 0; i < root.childCount; i++) EnsureHit(root.GetChild(i));
        }

        static void EnsureHit(Transform a)
        {
            if (a == null) return;
            if (a.GetComponentInChildren<Collider>() == null)
            {
                var box = a.gameObject.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 1.05f, 0f);
                box.size = new Vector3(0.55f, 1.9f, 0.55f);
            }
            if (a.GetComponent<Sp01Piece>() == null) a.gameObject.AddComponent<Sp01Piece>().pieceId = a.name;
            if (a.GetComponent<MeshRenderer>() != null && a.GetComponent<ByteDance.PICO.SpatialAdapter.Component.SpatialAdapterHoverEffect>() == null)
                a.gameObject.AddComponent<ByteDance.PICO.SpatialAdapter.Component.SpatialAdapterHoverEffect>();
        }
    }
}
