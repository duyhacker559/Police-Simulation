using System;

namespace PoliceSimulation.Interrogation
{
    [Serializable]
    public class InterrogationSaveRoot
    {
        public int schemaVersion = 1;
        public int contentVersion = 1;
        public string savedAtUtc;
        public CaseRuntimeState caseState;
    }
}
