using System;
using System.Collections.Generic;

namespace PoliceInterrogation
{
    /// <summary>
    /// OR-of-ANDs condition set: succeeds when at least one non-empty ConditionGroup in anyOf passes.
    /// Empty ConditionSets fail closed.
    /// </summary>
    [Serializable]
    public class ConditionSet
    {
        public List<ConditionGroup> anyOf = new List<ConditionGroup>();

        public bool HasConditions
        {
            get
            {
                if (anyOf == null || anyOf.Count == 0) return false;
                for (int i = 0; i < anyOf.Count; i++)
                {
                    if (anyOf[i] != null && anyOf[i].HasConditions) return true;
                }
                return false;
            }
        }

        public static ConditionSet FromSingleGroup(params ConditionData[] conditions)
        {
            var group = new ConditionGroup();
            if (conditions != null) group.allOf.AddRange(conditions);
            return new ConditionSet { anyOf = new List<ConditionGroup> { group } };
        }

        public static ConditionSet Always()
        {
            return FromSingleGroup(new ConditionData { type = ConditionType.Always });
        }
    }
}
