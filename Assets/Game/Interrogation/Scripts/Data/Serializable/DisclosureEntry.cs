using System;
using System.Collections.Generic;
using UnityEngine;

namespace PoliceInterrogation
{
    [Serializable]
    public class DisclosureEntry
    {
        public string disclosureId;
        public DisclosureLevel level = DisclosureLevel.Hint;
        public bool useCanonicalContent;

        [TextArea(2, 6)]
        public string content;

        public List<string> searchAliases = new List<string>();
        public ConditionSet conditions = new ConditionSet();
    }
}
