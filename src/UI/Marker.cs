using UnityEngine;

namespace GrannyCoop.UI
{
    /// <summary>The screen position of a marker for a place in the house, visible or not.</summary>
    internal readonly struct Marker
    {
        private const float EdgeMargin = 0.11f;

        public readonly Vector2 Spot;

        /// <summary>The direction from the middle of the screen if the place is off screen.</summary>
        public readonly Vector2 Way;
        public readonly bool IsOutside;

        public Marker(Camera view, Vector3 place)
        {
            Vector3 at = view.WorldToScreenPoint(place);
            Vector2 centre = new Vector2(Screen.width, Screen.height) * 0.5f, way = new Vector2(at.x, at.y) - centre;
            bool isBehind = at.z <= 0;
            if (isBehind) way = -way;
            float edge = Mathf.Min(Screen.width, Screen.height) * EdgeMargin;
            Vector2 half = centre - new Vector2(edge, edge);
            float reach = new Vector2(way.x / half.x, way.y / half.y).magnitude;
            IsOutside = isBehind || reach > 1;
            if (IsOutside)
            {
                if (reach < 0.01f)
                {
                    way = new Vector2(0, -half.y);
                    reach = 1;
                }
                way /= reach;
            }
            Spot = centre + way;
            Way = way.normalized;
        }
    }
}
