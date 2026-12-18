using System;
using UnityEngine;

namespace UntangleCat.Data
{
    /// <summary>
    /// Optional gameplay modifier attached to both cats of a yarn strand.
    /// Integer values map directly to serialized JSON for full backwards compatibility.
    /// </summary>
    public enum StrandModifierType
    {
        None = 0,
        Lock = 1,
        Key = 2,
        Ice = 3
    }

    /// <summary>
    /// Definition of a single yarn strand connecting two matching cat heads.
    /// Supports both 3-point quadratic Bezier curves and multi-point polyline paths,
    /// plus optional Lock/Key dependency and Ice countdown freeze modifiers.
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
        public Vector2[] handles;
        public bool hasUnlockDependency;
        public int unlockedBy;
        public int modifierType;
        public string modifierColor;
        public int unlockTargetId;
        public bool hasUnlockTarget;
        public int iceCount;

        public bool HasPath => path != null && path.Length >= 2;
        public bool HasHandles => handles != null && handles.Length >= 2;
        public int UnlockedById => hasUnlockDependency ? unlockedBy : -1;
        public int UnlockTargetId => hasUnlockTarget ? unlockTargetId : -1;

        public StrandModifierType EffectiveModifierType
        {
            get
            {
                if (modifierType == (int)StrandModifierType.Lock) return StrandModifierType.Lock;
                if (modifierType == (int)StrandModifierType.Key) return StrandModifierType.Key;
                if (modifierType == (int)StrandModifierType.Ice) return StrandModifierType.Ice;
                if (hasUnlockDependency) return StrandModifierType.Lock;
                if (iceCount > 0) return StrandModifierType.Ice;
                return StrandModifierType.None;
            }
        }

        public bool IsLockModifier => EffectiveModifierType == StrandModifierType.Lock || hasUnlockDependency;
        public bool IsKeyModifier => EffectiveModifierType == StrandModifierType.Key;
        public bool IsIceModifier => EffectiveModifierType == StrandModifierType.Ice && iceCount > 0;

        public YarnStrandData(int id, int colorIndex, Vector2 startPos, Vector2 controlPos, Vector2 endPos, int layerOrder)
        {
            this.id = id;
            this.colorIndex = colorIndex;
            this.startPos = startPos;
            this.controlPos = controlPos;
            this.endPos = endPos;
            this.layerOrder = layerOrder;
            this.path = null;
            this.handles = null;
            this.hasUnlockDependency = false;
            this.unlockedBy = 0;
            this.modifierType = (int)StrandModifierType.None;
            this.modifierColor = null;
            this.unlockTargetId = 0;
            this.hasUnlockTarget = false;
            this.iceCount = 0;
        }
    }
}
