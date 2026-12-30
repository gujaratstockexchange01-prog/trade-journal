using BharatTruck.Core;
using UnityEngine;

namespace BharatTruck.UI
{
    /// <summary>Makes a menu smaller where a notch or a narrow screen leaves less room than it needs.</summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class SheetFitter : MonoBehaviour
    {
        private Vector2 fitted;

        private void OnEnable() => fitted = Vector2.zero;

        private void Update()
        {
            Vector2 room = ((RectTransform)transform.parent).rect.size;
            if (room == fitted || room.x <= 0f || room.y <= 0f) return;
            fitted = room;
            transform.localScale = Vector3.one * UiPlan.SheetScale(room.x, room.y);
        }
    }
}
