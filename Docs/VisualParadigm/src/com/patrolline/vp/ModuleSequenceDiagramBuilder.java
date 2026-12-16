package com.patrolline.vp;

import com.vp.plugin.DiagramManager;
import com.vp.plugin.diagram.IConnectorUIModel;
import com.vp.plugin.diagram.IDiagramElement;
import com.vp.plugin.diagram.IInteractionDiagramUIModel;
import com.vp.plugin.diagram.connector.IMessageUIModel;
import com.vp.plugin.model.IActionTypeCall;
import com.vp.plugin.model.IActionTypeReturn;
import com.vp.plugin.model.ICombinedFragment;
import com.vp.plugin.model.IInteractionConstraint;
import com.vp.plugin.model.IInteractionLifeLine;
import com.vp.plugin.model.IInteractionOperand;
import com.vp.plugin.model.IMessage;
import com.vp.plugin.model.factory.IModelElementFactory;

import java.awt.Point;
import java.util.ArrayList;
import java.util.List;

public final class ModuleSequenceDiagramBuilder {

    private ModuleSequenceDiagramBuilder() {}

    public static List<IInteractionDiagramUIModel> buildAll(DiagramManager dm, IModelElementFactory f) {
        List<IInteractionDiagramUIModel> list = new ArrayList<>();
        list.add(build01NetworkLobby(dm, f));
        list.add(build02PlayerInput(dm, f));
        list.add(build03InventoryShop(dm, f));
        list.add(build04CombatDamage(dm, f));
        list.add(build05NpcArrest(dm, f));
        list.add(build06MinorCase(dm, f));
        list.add(build07MajorCase(dm, f));
        list.add(build08InterrogationTurn(dm, f));
        list.add(build09InterrogationDeal(dm, f));
        return list;
    }

    // =========================================================================
    // 1) Network & Lobby (Create/Join Room, PlayerRegistry, SpawnPlayers)
    // =========================================================================
    private static IInteractionDiagramUIModel build01NetworkLobby(DiagramManager dm, IModelElementFactory f) {
        SeqCtx s = new SeqCtx(dm, f, "01_Seq_Network_Lobby",
                new String[]{"Người chơi (UI)", "LobbyNetworkManager", "Photon NetworkRunner", "PlayerRegistry", "SpawnPlayers", "GameManager"},
                225, 175, 810);

        s.call(0, 1, 105, "CreateRoom() / JoinRoom(roomName)");
        s.call(1, 2, 145, "StartGame(Host / Client, roomName)");

        s.alt(0, 5, 175,
                "Phòng hợp lệ và chưa đủ 4 người", 340,
                "Sai tên phòng hoặc phòng đã đủ 4/4", 120);
        // op1 starts 197 -> first msg >= 250; op2 starts 537 -> first msg >= 590
        s.reply(2, 1, 250, "OnConnectedToServer() / OnPlayerJoined()");
        s.call(1, 3, 290, "Submit(LocalPlayerNickName, classIndex)");
        s.self(3, 325, "Lưu LobbyPlayerData & phát sự kiện Changed");
        s.reply(3, 0, 380, "Cập nhật RoomEntryUI & PlayerEntryUI");
        s.call(0, 1, 420, "Host nhấn Bắt đầu -> LoadScene(Game.unity)");
        s.call(2, 4, 460, "OnPlayerJoined(runner, player)");
        s.call(4, 3, 500, "TryGet(player, LobbyPlayerData)");

        s.reply(2, 1, 590, "OnShutdown() / ConnectFailed");
        s.reply(1, 0, 630, "Hiển thị thông báo lỗi tại Menu.unity");

        s.call(4, 5, 690, "Spawn Player đúng ClassIndex & đồng bộ trạng thái");
        s.reply(5, 0, 735, "Khởi tạo HUD và bắt đầu ca trực Co-op");
        return s.d;
    }

    // =========================================================================
    // 2) Player Input, FixedUpdateNetwork & Interact / Revive
    // =========================================================================
    private static IInteractionDiagramUIModel build02PlayerInput(DiagramManager dm, IModelElementFactory f) {
        SeqCtx s = new SeqCtx(dm, f, "02_Seq_Player_Input",
                new String[]{"Người chơi", "PlayerInputCollector", "Player (Host)", "IPromptSource / Target", "PlayerUI"},
                235, 180, 770);

        s.call(0, 1, 105, "Thao tác di chuyển / ngắm / tương tác (Input System)");
        s.call(1, 2, 145, "OnInput() -> đóng gói PlayerNetworkInput (64 Hz)");
        s.self(2, 180, "FixedUpdateNetwork(): di chuyển, ConsumeMana(v)");
        s.call(2, 3, 235, "TryGetPrompt(player, info)");
        s.reply(3, 2, 275, "PromptInfo (nhãn phím [E] / [C] / [Q])");
        s.call(2, 4, 315, "Hiển thị gợi ý tương tác & chỉ số HP/Mana");
        s.call(0, 2, 360, "RequestInteract(targetId, action)");

        s.alt(1, 4, 390,
                "Tương tác vật thể / NPC bình thường", 130,
                "Mục tiêu là đồng đội bị gục (fallen == true)", 165);
        // op1 starts 412 -> first msg 465; op2 starts 542 -> first msg 595
        s.call(2, 3, 465, "Interact(player, action)");
        s.reply(3, 2, 505, "Thực thi hành động & đồng bộ Networked");

        s.call(2, 3, 595, "TryRevive(target) -> Rpc_RevivePlayer()");
        s.reply(3, 2, 635, "Revive(): hồi phục trạng thái chiến đấu");
        s.call(2, 4, 675, "Cập nhật HUD trạng thái tổ đội");
        return s.d;
    }

    // =========================================================================
    // 3) Inventory, Pickup, Equip, Shop & BlackSmith
    // =========================================================================
    private static IInteractionDiagramUIModel build03InventoryShop(DiagramManager dm, IModelElementFactory f) {
        SeqCtx s = new SeqCtx(dm, f, "03_Seq_Inventory_Shop",
                new String[]{"Người chơi", "PlayerInventory", "ItemObject / Shop / BlackSmith", "StatModifiers", "HealthSystem"},
                235, 185, 820);

        s.call(0, 1, 105, "PickUpItem(itemObject)");
        s.call(1, 2, 145, "Xác thực quyền nhặt trên Host (chống trùng lặp)");
        s.reply(2, 1, 185, "Trả ItemInstance & hủy ItemObject trên bản đồ");
        s.self(1, 220, "AddItem(item) -> cập nhật danh sách Items");
        s.call(0, 1, 275, "Wearing(item, slot) / Holding(item)");
        s.call(1, 3, 315, "Cập nhật equip modifiers từ Item.modifiers");
        s.call(1, 4, 355, "calculateArmor(Armor, holdingItem)");

        s.alt(0, 4, 390,
                "Mua bán tại Shop hoặc nâng cấp tại BlackSmith (đủ tiền)", 215,
                "Không đủ tiền mặt (cash < cost)", 125);
        // op1 starts 412 -> first msg 468; op2 starts 627 -> first msg 682
        s.call(0, 1, 468, "UseShop(shop) / UseBlackSmith(blackSmith)");
        s.call(1, 2, 508, "Kiểm tra ShopData / BlackSmithData & giá trị cost");
        s.reply(2, 1, 548, "Xác nhận giao dịch -> trừ tiền & AddItem / nâng cấp");
        s.reply(1, 0, 588, "Cập nhật kho đồ PlayerUI & số dư tiền mặt");

        s.reply(2, 1, 682, "Từ chối giao dịch (thiếu số dư)");
        s.reply(1, 0, 722, "Thông báo không đủ tiền trên giao diện");
        return s.d;
    }

    // =========================================================================
    // 4) Combat, Projectile/AreaAttack, DamageEffect & Enemy Reaction
    // =========================================================================
    private static IInteractionDiagramUIModel build04CombatDamage(DiagramManager dm, IModelElementFactory f) {
        SeqCtx s = new SeqCtx(dm, f, "04_Seq_Combat_Damage",
                new String[]{"Attacker (Player/Enemy)", "GameManager", "Projectile / AreaAttack", "HealthSystem", "Enemy / EnemyAI"},
                235, 180, 860);

        s.call(0, 1, 105, "Attack() -> yêu cầu tạo đòn bắn / vùng đánh cận chiến");
        s.call(1, 2, 145, "Initialize(ProjectileData) / Initiate(AreaInstance)");
        s.call(2, 3, 185, "Kiểm tra va chạm & IsTargetedBy(TargetMask)");
        s.call(2, 3, 225, "TakeDamage(damage, attacker) & addEffect(DamageEffect)");
        s.self(3, 260, "Giảm CurrentArmor, trừ CurrentHealth, cập nhật Modify");
        s.call(3, 1, 315, "ShowDamage(pos, dmg) & SummonEffect(particleId, pos)");

        s.opt(2, 4, 345, "Đòn đánh có chỉ số làm choáng (stun > 0)", 115);
        // op starts 367 -> first msg 422
        s.call(2, 4, 422, "Stunned(duration) [qua IStunnable]");
        s.self(4, 442, "Tạm dừng NavMeshAgent");

        s.alt(2, 4, 500,
                "CurrentHealth <= 0 (Hạ gục)", 135,
                "Morale thấp & canSurrender == true", 135);
        // op1 starts 522 -> first msg 578; op2 starts 657 -> first msg 712
        s.call(3, 4, 578, "Dying() -> EnemyDeathCall.Death()");
        s.call(4, 1, 618, "Rơi vật phẩm từ LootPackage & cập nhật mục tiêu");

        s.call(3, 4, 712, "Surrender() -> buông vũ khí chờ bắt giữ");
        s.reply(4, 0, 755, "Chuyển sang trạng thái có thể tương tác bắt giữ");
        return s.d;
    }

    // =========================================================================
    // 5) NPC Detain, Carry, DropOffZone & Reputation Sync
    // =========================================================================
    private static IInteractionDiagramUIModel build05NpcArrest(DiagramManager dm, IModelElementFactory f) {
        SeqCtx s = new SeqCtx(dm, f, "05_Seq_NPC_Arrest",
                new String[]{"Player", "Npc", "DropOffZone", "ReputationSystem", "GameManager"},
                235, 175, 790);

        s.call(0, 1, 105, "Khống chế / đối chất -> AddGuilt(v) hoặc TriggerSurrender()");
        s.self(1, 140, "Chuyển NpcState sang Surrender hoặc Down");
        s.call(0, 1, 195, "CanDetain(player)");
        s.reply(1, 0, 235, "Cho phép bắt giữ (true)");
        s.call(0, 1, 275, "Detain(player) -> Hold(carryAnchor)");
        s.self(0, 310, "IsCarrying = true; áp giải nghi phạm về đồn cảnh sát");
        s.call(0, 2, 365, "Kiểm tra DropOffZone.Contains(playerPos)");

        s.alt(0, 4, 395,
                "Trong vùng DropOffZone hợp lệ", 210,
                "Người chơi thả nghi phạm ngoài vùng bàn giao", 125);
        // op1 starts 417 -> first msg 472; op2 starts 627 -> first msg 682
        s.call(0, 1, 472, "Release() & ClearCriminal() -> phát sự kiện Npc.Arrested");
        s.call(2, 3, 512, "Add(rewardDelta, 'Arrested', source)");
        s.call(3, 4, 552, "BroadcastReputation(value, delta, reason)");
        s.reply(4, 0, 592, "Đồng bộ điểm uy tín & cập nhật tiến độ vụ án");

        s.call(0, 1, 682, "Release() (chưa tính hoàn thành bàn giao)");
        s.reply(1, 0, 722, "IsCarrying = false; nghi phạm giữ trạng thái tại chỗ");
        return s.d;
    }

    // =========================================================================
    // 6) MinorCase Lifecycle (Schedule -> Spawn -> Tick -> Complete / Timeout)
    // =========================================================================
    private static IInteractionDiagramUIModel build06MinorCase(DiagramManager dm, IModelElementFactory f) {
        SeqCtx s = new SeqCtx(dm, f, "06_Seq_MinorCase",
                new String[]{"DayNightCycle2D", "MinorCaseSystem", "NpcSpawner / Building", "MapMarkers", "ReputationSystem", "GameManager / HUD"},
                220, 175, 820);

        s.call(0, 1, 105, "Mốc thời gian trong ngày -> kích hoạt sinh vụ án mới");
        s.self(1, 140, "Chọn MinorCaseData (6 dạng) & khởi tạo Case");
        s.call(1, 2, 195, "SpawnCriminal() / SetRobbed(true) / đặt vật chứng");
        s.call(1, 3, 235, "Đặt điểm đánh dấu vị trí vụ án trên bản đồ");
        s.call(1, 5, 275, "SyncCaseHud(payload) -> MinorCaseHUD.Apply(payload)");

        s.loop(0, 2, 310, "Mỗi khung hình mô phỏng (vụ án đang Active)", 90);
        // op starts 332 -> first msg 388
        s.call(0, 1, 388, "Tick(dt): giảm hoursLeft & theo dõi tiến độ done / total");

        s.alt(1, 5, 440,
                "Hoàn thành đủ mục tiêu (done == total)", 165,
                "Hết thời hạn (hoursLeft <= 0)", 165);
        // op1 starts 462 -> first msg 518; op2 starts 627 -> first msg 682
        s.call(1, 4, 518, "Add(+rewardReputation, 'MinorCaseCompleted')");
        s.call(1, 3, 558, "Xóa marker hoàn thành");
        s.call(1, 5, 598, "SyncCaseHud(payload) & phát thông báo hoàn thành");

        s.call(1, 4, 682, "Add(-failReputationPenalty, 'MinorCaseFailed')");
        s.call(1, 3, 722, "Xóa marker & dọn thực thể hết hạn");
        s.call(1, 5, 762, "SyncCaseHud(payload) & cảnh báo trừ uy tín");
        return s.d;
    }

    // =========================================================================
    // 7) MajorCase Graph Progression, AI Link & Win Vote
    // =========================================================================
    private static IInteractionDiagramUIModel build07MajorCase(DiagramManager dm, IModelElementFactory f) {
        SeqCtx s = new SeqCtx(dm, f, "07_Seq_MajorCase",
                new String[]{"MajorCaseSystem", "InterrogationSessionRunner", "Npc / Building", "ReputationSystem", "GameManager", "MajorCaseHUD / WinUI"},
                225, 180, 910);

        s.self(0, 95, "StartRandom(): tạo Run & 9 NodeState (informant=Active)");
        s.call(0, 1, 150, "LoadCaseAsync(MajorCaseData.aiCase, runId)");
        s.call(0, 2, 190, "Sinh NPC mục tiêu & đánh dấu Building liên quan");
        s.call(0, 4, 230, "SyncMajorHud(payload) -> Rpc_MajorHud (chia mảnh)");
        s.call(4, 5, 270, "MajorCaseHUD.ApplyChunk(part, parts, chunk)");

        s.loop(0, 4, 305, "Điều tra từng nút đầu mối trên đồ thị phụ thuộc", 185);
        // op starts 327 -> first msg 382
        s.call(1, 0, 382, "Hoàn thành completeOnFactIds / CollectEvidenceForMajorNode()");
        s.self(0, 415, "Đánh dấu nút Completed & kiểm tra requires mở reveals -> Active");
        s.call(0, 4, 470, "SyncMajorHud(payload) cập nhật nút mới cho cả đội");

        s.call(2, 0, 535, "Sự kiện bắt giữ Boss Mr. Kane (bossArrested = true)");
        s.call(0, 3, 575, "Add(+80, 'MajorCaseCompleted')");
        s.call(0, 4, 615, "BeginWinVote(caseName, caseColor)");
        s.call(4, 5, 655, "MajorCaseWinUI.Show() & UpdateVotes(cont, leave, total)");
        s.call(5, 4, 695, "CastWinVote(continuePlaying)");

        s.alt(0, 4, 725,
                "Đội chọn tiếp tục chơi (ContinueAfterVote)", 75,
                "Đội chọn kết thúc phiên (EndSession)", 75);
        // op1 starts 747 -> msg 802; op2 starts 822 -> msg 877
        s.call(4, 0, 802, "ContinueAfterVote() -> mở chuyên án mới");
        s.call(4, 0, 877, "EndSession() -> UnloadCase() & ReturnToMenu()");
        return s.d;
    }

    // =========================================================================
    // 8) Interrogation Pipeline + Hybrid RAG + Fail-Closed Disclosure + Rollback
    // =========================================================================
    private static IInteractionDiagramUIModel build08InterrogationTurn(DiagramManager dm, IModelElementFactory f) {
        SeqCtx s = new SeqCtx(dm, f, "08_Seq_Interrogation_Turn",
                new String[]{"Player / CanvasUI", "InterrogationGameBridge", "SessionRunner", "TurnCoordinator", "IntentAnalyzer (LLM 1)", "HybridRAG & Disclosure", "ActorService & Guard", "CaseSaveRepository"},
                205, 165, 920);

        s.call(0, 1, 105, "Rpc_AiInterrogationTurn(npcId, msg, evId, price)");
        s.call(1, 2, 142, "Kiểm tra node khóa -> SubmitTurnAsync(...)");
        s.call(2, 3, 180, "ExecuteTurnAsync(TurnInput)");
        s.call(3, 7, 218, "Khóa _busyNpcIds & chụp preTurnSnapshot");

        s.call(3, 4, 258, "AnalyzeAsync(msg, deals) [T=0.1]");
        s.reply(4, 3, 295, "IntentResult + targetDealId + proposedPrice");
        s.self(3, 330, "ResolveEvidence + NegotiationEngine + Psych(0f)");

        s.call(3, 5, 382, "HybridRAGService.RetrieveAsync(query)");
        s.alt(4, 6, 408,
                "BGE-M3 khả dụng -> Vector + BM25 + RRF", 62,
                "Embedding lỗi -> hạ cấp tất định BM25 tiếng Việt", 62);
        s.self(5, 456, "TopK ngữ nghĩa + từ khóa");
        s.self(5, 518, "Thuần VietnameseKeywordMatcher");

        s.self(5, 570, "DisclosureEngine.Authorize() [Fail-Closed]");
        s.reply(5, 3, 622, "AuthorizedContext (allowedClaims + coverStory)");

        s.call(3, 6, 660, "StrategyDirector -> ActorContextBuilder -> GenerateReplyAsync [T=0.35]");
        s.self(6, 692, "ResponseGuard.ValidateAndSanitize()");
        s.reply(6, 3, 742, "SanitizedReply / Lỗi HTTP-Timeout 30s");

        s.alt(0, 7, 768,
                "Hợp lệ -> Commit nguyên tử", 68,
                "Exception / Timeout -> Rollback & mở khóa", 68);
        // op1 starts 790 -> msg 842; op2 starts 858 -> msg 910
        s.call(3, 7, 842, "Save(CaseState, MemoryRecord, TestimonyRecord) -> Rpc_SyncAiInterrogation");
        s.call(3, 7, 908, "Rollback(preTurnSnapshot) & unlock _busyNpcIds -> báo lỗi kiểm tra LM Studio");
        return s.d;
    }

    // =========================================================================
    // 9) Interrogation Deal Negotiation & Money Deal Confirmation Popup
    // =========================================================================
    private static IInteractionDiagramUIModel build09InterrogationDeal(DiagramManager dm, IModelElementFactory f) {
        SeqCtx s = new SeqCtx(dm, f, "09_Seq_Interrogation_Deal",
                new String[]{"Player (CanvasUI)", "InterrogationGameBridge", "TurnCoordinator", "NegotiationEngine", "CaseState / DealState", "CaseSaveRepository"},
                225, 175, 830);

        s.call(0, 1, 105, "Gửi câu hỏi kèm mức đề xuất tiền mặt (offerPrice)");
        s.call(1, 2, 145, "ExecuteTurnAsync(npcId, msg, proposedPrice)");
        s.call(2, 3, 185, "FindPlayerTargetDeal() / FindNpcInitiatedOffer()");
        s.call(3, 4, 225, "ProposeDeal() -> DealState.Propose(price, terms)");
        s.reply(3, 2, 265, "DealDirective (ProposeMoneyDeal, dealId, price)");
        s.reply(2, 1, 305, "Trả lời NPC + yêu cầu xác nhận thỏa thuận");
        s.reply(1, 0, 345, "Rpc_OfferAiMoneyDeal(dealId, cost) -> mở popup xác nhận");

        s.alt(0, 5, 380,
                "Người chơi chọn Chấp nhận & đủ số dư tiền mặt", 265,
                "Người chơi chọn Để sau hoặc không đủ tiền", 130);
        // op1 starts 402 -> first msg 458; op2 starts 667 -> first msg 722
        s.call(0, 1, 458, "OnAiDealAccepted(npc, player, dealId)");
        s.call(1, 2, 496, "AcceptPendingDealAsync(npcId, dealId)");
        s.call(2, 3, 534, "ConfirmAndFulfillMoneyDeal(deal, caseState, npcState)");
        s.call(3, 4, 572, "TryProcessDealPayment(dealId, price) [IsPaymentProcessed=true]");
        s.call(2, 5, 610, "Mở khóa authorizedFacts & Save(CaseState)");
        s.reply(1, 0, 646, "Cập nhật số dư, đóng popup & hiển thị thoại tiết lộ đầu mối");

        s.call(0, 1, 722, "Đóng popup (không gửi xác nhận trừ tiền)");
        s.reply(1, 0, 764, "Giữ nguyên số dư tiền mặt & trạng thái DealState=Proposed");
        return s.d;
    }

    // =========================================================================
    // Compact Layout Helper for Clean Non-Overlapping Sequence Diagrams
    // =========================================================================
    private static final class SeqCtx {
        final DiagramManager dm;
        final IModelElementFactory f;
        final IInteractionDiagramUIModel d;
        final IInteractionLifeLine[] lls;
        final int[] xs;
        final int[] cx;
        final int llW;

        SeqCtx(DiagramManager dm, IModelElementFactory f, String name, String[] names,
               int colStep, int llW, int llH) {
            this.dm = dm;
            this.f = f;
            this.llW = llW;
            this.d = (IInteractionDiagramUIModel) dm.createDiagram(DiagramManager.DIAGRAM_TYPE_INTERACTION_DIAGRAM);
            this.d.setName(name);
            VpStyleUtil.configureDiagramDefaults(d, false);
            d.setShowSequenceNumbers(true);
            d.setShowActivations(true);
            d.setAutoExtendActivations(true);
            d.setShowMessageName(true);

            int n = names.length;
            this.lls = new IInteractionLifeLine[n];
            this.xs = new int[n];
            this.cx = new int[n];
            for (int i = 0; i < n; i++) {
                xs[i] = 30 + i * colStep;
                cx[i] = xs[i] + llW / 2;
                IInteractionLifeLine ll = f.createInteractionLifeLine();
                ll.setName(names[i]);
                VpStyleUtil.place(dm, d, ll, xs[i], 30, llW, llH, VpStyleUtil.FILL_SOFT_BLUE);
                lls[i] = ll;
            }
        }

        void call(int fromIdx, int toIdx, int y, String label) {
            IMessage m = f.createMessage();
            m.setName(label);
            m.setType(IMessage.TYPE_MESSAGE);
            IActionTypeCall act = f.createActionTypeCall();
            m.setActionType(act);
            m.setFrom(lls[fromIdx]);
            m.setTo(lls[toIdx]);
            styleMsg(dm.createConnector(d, m, lls[fromIdx].getMasterView(), lls[toIdx].getMasterView(),
                    new Point[]{new Point(cx[fromIdx], y), new Point(cx[toIdx], y)}));
        }

        void reply(int fromIdx, int toIdx, int y, String label) {
            IMessage m = f.createMessage();
            m.setName(label);
            m.setType(IMessage.TYPE_MESSAGE);
            IActionTypeReturn ret = f.createActionTypeReturn();
            m.setActionType(ret);
            m.setFrom(lls[fromIdx]);
            m.setTo(lls[toIdx]);
            styleMsg(dm.createConnector(d, m, lls[fromIdx].getMasterView(), lls[toIdx].getMasterView(),
                    new Point[]{new Point(cx[fromIdx], y), new Point(cx[toIdx], y)}));
        }

        void self(int idx, int y, String label) {
            IMessage m = f.createMessage();
            m.setName(label);
            m.setType(IMessage.TYPE_SELF_MESSAGE);
            IActionTypeCall act = f.createActionTypeCall();
            m.setActionType(act);
            m.setFrom(lls[idx]);
            m.setTo(lls[idx]);
            styleMsg(dm.createConnector(d, m, lls[idx].getMasterView(), lls[idx].getMasterView(),
                    new Point[]{new Point(cx[idx], y), new Point(cx[idx] + 44, y), new Point(cx[idx] + 44, y + 24), new Point(cx[idx], y + 24)}));
        }

        void alt(int leftCol, int rightCol, int y, String guard1, int h1, String guard2, int h2) {
            int x = xs[leftCol] - 12;
            int w = (xs[rightCol] + llW) - x + 12;
            int headerH = 22;
            ICombinedFragment frag = f.createCombinedFragment();
            frag.setInteractionOperator(ICombinedFragment.INTERACTION_OPERATOR_ALT);
            IInteractionOperand op1 = frag.createInteractionOperand();
            setGuard(op1, guard1);
            IInteractionOperand op2 = frag.createInteractionOperand();
            setGuard(op2, guard2);
            IDiagramElement ui = VpStyleUtil.place(dm, d, frag, x, y, w, headerH + h1 + h2, null);
            VpStyleUtil.placeChild(dm, d, ui, op1, x, y + headerH, w, h1, null);
            VpStyleUtil.placeChild(dm, d, ui, op2, x, y + headerH + h1, w, h2, null);
        }

        void opt(int leftCol, int rightCol, int y, String guard, int h) {
            singleFrag(ICombinedFragment.INTERACTION_OPERATOR_OPT, leftCol, rightCol, y, guard, h);
        }

        void loop(int leftCol, int rightCol, int y, String guard, int h) {
            singleFrag(ICombinedFragment.INTERACTION_OPERATOR_LOOP, leftCol, rightCol, y, guard, h);
        }

        private void singleFrag(String operator, int leftCol, int rightCol, int y, String guard, int h) {
            int x = xs[leftCol] - 12;
            int w = (xs[rightCol] + llW) - x + 12;
            int headerH = 22;
            ICombinedFragment frag = f.createCombinedFragment();
            frag.setInteractionOperator(operator);
            IInteractionOperand op = frag.createInteractionOperand();
            setGuard(op, guard);
            IDiagramElement ui = VpStyleUtil.place(dm, d, frag, x, y, w, headerH + h, null);
            VpStyleUtil.placeChild(dm, d, ui, op, x, y + headerH, w, h, null);
        }

        private void setGuard(IInteractionOperand op, String text) {
            IInteractionConstraint c = f.createInteractionConstraint();
            c.setConstraint(text);
            op.setGuard(c);
        }

        private void styleMsg(IDiagramElement el) {
            IConnectorUIModel c = VpStyleUtil.styleConnector(el, true);
            if (c instanceof IMessageUIModel) {
                IMessageUIModel mui = (IMessageUIModel) c;
                mui.setShowMessageName(IMessageUIModel.SHOW_MESSAGE_NAME_YES);
                mui.setShowMessageOperationSignature(IMessageUIModel.SHOW_MSG_OPERATION_SIGNATURE_HIDE);
                mui.setRequestResetCaption(true);
                mui.setRequestResetCaptionSize(true);
            }
        }
    }
}
