using System;
using UnityEngine;

namespace PoliceSimulation.Interrogation.Integration
{
    [DisallowMultipleComponent]
    public class NpcInterrogationAdapter : MonoBehaviour
    {
        [Header("LLM Interrogation")]
        public bool useLlmInterrogation = true;
        public string npcDefinitionId = "npc_minh_01";
        public string npcPersistentId = "";
        public NpcInterrogationProfile profileOverride;

        private Npc _npc;
        private Player _activePlayer;
        private string _activePlayerPersistentId;

        private void Awake()
        {
            _npc = GetComponent<Npc>();
            if (string.IsNullOrEmpty(npcPersistentId))
            {
                npcPersistentId = $"{npcDefinitionId}_{GetInstanceID()}";
            }
        }

        public bool ShouldUseLlm()
        {
            if (!useLlmInterrogation) return false;
            var caseData = InterrogationServiceLocator.Instance.CaseData;
            if (profileOverride != null) return true;
            return caseData != null && caseData.npcProfiles.Exists(p => p.npcDefinitionId == npcDefinitionId);
        }

        public bool TryBeginSession(Player player, out string busyReason)
        {
            busyReason = null;
            if (player == null || _npc == null) return false;

            string playerPid = GetPlayerPersistentId(player);
            var ctrl = InterrogationServiceLocator.Instance.Controller;
            if (!ctrl.TryOpenSession(
                "warehouse_inst_01",
                npcPersistentId,
                npcDefinitionId,
                playerPid,
                out var session,
                out busyReason))
            {
                return false;
            }

            _activePlayer = player;
            _activePlayerPersistentId = playerPid;
            player.Rpc_OpenLlmInterrogation(_npc.Object.Id, _npc.DisplayName, npcPersistentId);
            return true;
        }

        public void EndSessionFromLifecycle(string reason = null)
        {
            if (InterrogationServiceLocator.HasInstance)
                InterrogationServiceLocator.Instance.Controller.CloseSession(npcPersistentId);

            if (_activePlayer != null)
            {
                _activePlayer.Rpc_CloseLlmInterrogation(reason ?? string.Empty);
                _activePlayer = null;
                _activePlayerPersistentId = null;
            }
        }

        public async void HandleClientTurnRequest(
            Player sender,
            int commandTypeInt,
            string inputText,
            string targetId,
            string turnId)
        {
            if (_npc == null || !_npc.Object.HasStateAuthority) return;
            if (sender == null || sender != _activePlayer) return;
            if (_npc.State != NpcState.Talking)
            {
                sender.Rpc_LlmInterrogationResult(turnId, string.Empty, true, "NPC không còn ở trạng thái nói chuyện.", true);
                return;
            }

            if (Vector2.Distance(sender.transform.position, _npc.transform.position) > _npc.interactRange + 2.0f)
            {
                EndSessionFromLifecycle("Bạn đã rời khỏi phạm vi thẩm vấn.");
                return;
            }

            var cmd = (TurnCommandType)commandTypeInt;
            var ctrl = InterrogationServiceLocator.Instance.Controller;

            try
            {
                TurnResult result = await ctrl.SubmitTurnAsync(
                    npcPersistentId,
                    _activePlayerPersistentId,
                    cmd,
                    inputText,
                    targetId,
                    Time.time,
                    turnId);

                if (this == null || _npc == null || _npc.State != NpcState.Talking || sender != _activePlayer)
                    return;

                sender.Rpc_LlmInterrogationResult(
                    result.turnId ?? turnId,
                    result.finalDialogue ?? string.Empty,
                    result.isError,
                    result.errorMessage ?? string.Empty,
                    result.endConversation);
            }
            catch (Exception ex)
            {
                if (sender != null)
                    sender.Rpc_LlmInterrogationResult(turnId, string.Empty, true, ex.Message, false);
            }
        }

        public static string GetPlayerPersistentId(Player player)
        {
            if (player == null || player.Object == null) return "player_host";
            return $"player_{player.Object.InputAuthority.PlayerId}";
        }

        private void OnDestroy()
        {
            if (InterrogationServiceLocator.HasInstance && !string.IsNullOrEmpty(npcPersistentId))
                InterrogationServiceLocator.Instance.Controller.CloseSession(npcPersistentId);
        }
    }
}
