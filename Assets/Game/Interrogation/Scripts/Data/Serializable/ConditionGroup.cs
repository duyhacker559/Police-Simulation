using System;
using System.Collections.Generic;

namespace PoliceInterrogation
{
    /// <summary>
    /// AND group: succeeds only when every ConditionData in allOf evaluates to true.
    /// Empty groups fail closed.
    /// </summary>
    [Serializable]
    public class ConditionGroup
    {
        public List<ConditionData> allOf = new List<ConditionData>();

        public bool HasConditions => allOf != null && allOf.Count > 0;
    }
}
