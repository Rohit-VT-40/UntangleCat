using System;
using UnityEngine;

namespace UntangleCat.Data
{
    /// <summary>
    /// Definition of a single yarn strand connecting two matching cat heads along a quadratic Bezier curve.
    /// Higher layerOrder renders on top and can block lower strands.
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

        public YarnStrandData(int id, int colorIndex, Vector2 startPos, Vector2 controlPos, Vector2 endPos, int layerOrder)
        {
            this.id = id;
            this.colorIndex = colorIndex;
            this.startPos = startPos;
            this.controlPos = controlPos;
            this.endPos = endPos;
            this.layerOrder = layerOrder;
        }
    }
}
