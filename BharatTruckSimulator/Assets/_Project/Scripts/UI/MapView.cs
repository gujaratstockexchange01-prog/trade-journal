using System.Collections.Generic;
using BharatTruck.Core;
using UnityEngine;
using UnityEngine.UI;

namespace BharatTruck.UI
{
    /// <summary>A map picture with the truck, the way and the goal on it: the whole world, or a window that moves with the truck.</summary>
    public sealed class MapView : MonoBehaviour
    {
        [SerializeField] private RawImage picture;
        [SerializeField] private RectTransform arrow, goalMark;
        [SerializeField] private RectTransform[] dots;
        [Tooltip("Metres across the window; 0 shows the whole world.")]
        [SerializeField] private float window;

        /// <summary>Metres across the window that moves with the truck.</summary>
        public float Reach { set => window = value; }

        public void Configure(RawImage image, RectTransform truckArrow, RectTransform goal, RectTransform[] wayDots, float metres)
        {
            picture = image;
            arrow = truckArrow;
            goalMark = goal;
            dots = wayDots;
            window = metres;
        }

        public void Show(WorldMap map, Vec3 truck, float headingDegrees, List<Vec3> way, Vec3? goal)
        {
            float across = window > 0f ? window : map.Size, size = picture.rectTransform.rect.width;
            Vector2 middle = window > 0f ? new Vector2(truck.X, truck.Z) : new Vector2(map.MinX + map.Size * 0.5f, map.MinZ + map.Size * 0.5f);
            float share = across / map.Size;
            picture.uvRect = new Rect((middle.x - map.MinX) / map.Size - share * 0.5f, (middle.y - map.MinZ) / map.Size - share * 0.5f, share, share);
            Put(arrow, truck);
            arrow.localRotation = Quaternion.Euler(0f, 0f, -headingDegrees);
            if (goal != null) Put(goalMark, goal.Value);
            else goalMark.gameObject.SetActive(false);

            // The way in as many dots as there are: close together near the truck, spread over the whole way on the big map.
            float step = window > 0f ? 1f : Mathf.Max(1f, way.Count / (float)dots.Length);
            for (int i = 0; i < dots.Length; i++)
            {
                int point = (int)(i * step);
                if (point < way.Count) Put(dots[i], way[point]);
                else dots[i].gameObject.SetActive(false);
            }

            void Put(RectTransform mark, Vec3 at)
            {
                Vector2 p = (new Vector2(at.X, at.Z) - middle) / across;
                bool inside = Mathf.Abs(p.x) < 0.5f && Mathf.Abs(p.y) < 0.5f;
                if (mark.gameObject.activeSelf != inside) mark.gameObject.SetActive(inside);
                if (inside) mark.anchoredPosition = p * size;
            }
        }
    }
}
