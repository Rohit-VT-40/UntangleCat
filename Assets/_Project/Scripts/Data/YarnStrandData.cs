using System;
using UnityEngine;

namespace UntangleCat.Data
{
    /// <summary>
    /// Definition of a single yarn strand connecting two matching cat heads.
    /// Supports both 3-point quadratic Bezier curves and multi-point polyline paths,
    /// plus optional dependency locking until another strand clears.
    /// </summary>
    [Serializable]
    public struct YarnStrandData
    {
        public int id;
        public int colorIndex;
        public Vector2 startPos;
        public Vector2 controlPos;
        public Vector2 endPos;
        public int layerOrder;
        public Vector2[] path;
        public bool hasUnlockDependency;
        public int unlockedBy;

        public bool HasPath => path != null && path.Length >= 2;
        public int UnlockedById => hasUnlockDependency ? unlockedBy : -1;

        public YarnStrandData(int id, int colorIndex, Vector2 startPos, Vector2 controlPos, Vector2 endPos, int layerOrder)
        {
            this.id = id;
            this.colorIndex = colorIndex;
            this.startPos = startPos;
            this.controlPos = controlPos;
            this.endPos = endPos;
            this.layerOrder = layerOrder;
            this.path = null;
            this.hasUnlockDependency = false;
            this.unlockedBy = 0;
        }
    }
}
