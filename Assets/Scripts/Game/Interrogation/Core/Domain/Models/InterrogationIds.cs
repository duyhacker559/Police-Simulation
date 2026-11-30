using System;

namespace PoliceSimulation.Interrogation
{
    [Serializable]
    public struct SessionKey : IEquatable<SessionKey>
    {
        public string caseInstanceId;
        public string npcPersistentId;
        public string playerPersistentId;
        public string sessionId;

        public bool Equals(SessionKey other) =>
            caseInstanceId == other.caseInstanceId &&
            npcPersistentId == other.npcPersistentId &&
            playerPersistentId == other.playerPersistentId &&
            sessionId == other.sessionId;

        public override bool Equals(object obj) => obj is SessionKey other && Equals(other);

        public override int GetHashCode() =>
            HashCode.Combine(caseInstanceId, npcPersistentId, playerPersistentId, sessionId);
    }

    [Serializable]
    public struct ExpectedVersions
    {
        public int sessionGeneration;
        public int npcStateVersion;
        public int caseStateVersion;
        public long sequenceNumber;
    }
}
