package com.patrolline.vp;

import com.vp.plugin.DiagramManager;
import com.vp.plugin.diagram.IClassDiagramUIModel;
import com.vp.plugin.diagram.IDiagramElement;
import com.vp.plugin.model.IClass;
import com.vp.plugin.model.IPackage;
import com.vp.plugin.model.factory.IModelElementFactory;

public final class ClassDiagramBuilder {

    private ClassDiagramBuilder() {}

    // -------------------------------------------------------------------------
    // 1) Hinh_3_2_ThucThe_PhanTich (Simplified domain entity model)
    // -------------------------------------------------------------------------
    public static IClassDiagramUIModel buildAnalysisEntities(DiagramManager dm, IModelElementFactory f) {
        IClassDiagramUIModel d = (IClassDiagramUIModel) dm.createDiagram(DiagramManager.DIAGRAM_TYPE_CLASS_DIAGRAM);
        d.setName("Hinh_3_2_ThucThe_PhanTich");
        VpStyleUtil.configureDiagramDefaults(d, true);

        // Package 1: Nguoi choi
        IPackage pkgPlayer = VpStyleUtil.makePackage(f, "Cụm Người chơi");
        IDiagramElement pkgPlayerUI = VpStyleUtil.place(dm, d, pkgPlayer, 25, 25, 560, 295, VpStyleUtil.FILL_LIGHT_GRAY);

        IClass nguoiChoi = cls(dm, d, pkgPlayer, pkgPlayerUI, f, "NguoiChoi", null, 45, 78, 220, 100, VpStyleUtil.FILL_WHITE,
                new String[]{"+ playerNick: string", "+ isHost: bool", "+ currency: int", "+ isCarrying: bool"});
        IClass lopNhanVat = cls(dm, d, pkgPlayer, pkgPlayerUI, f, "LopNhanVat", null, 330, 78, 235, 90, VpStyleUtil.FILL_WHITE,
                new String[]{"+ className: string", "+ baseHP / speed / money"});
        IClass khoDo = cls(dm, d, pkgPlayer, pkgPlayerUI, f, "KhoDo", null, 45, 220, 220, 72, VpStyleUtil.FILL_WHITE,
                new String[]{"+ slots: ItemSlot[]"});
        IClass vatPham = cls(dm, d, pkgPlayer, pkgPlayerUI, f, "VatPham", null, 330, 205, 235, 92, VpStyleUtil.FILL_WHITE,
                new String[]{"+ itemID: int", "+ clueId: string", "+ amount: int"});

        VpStyleUtil.connectAssoc(dm, d, f, nguoiChoi, v(nguoiChoi), lopNhanVat, v(lopNhanVat), "chọn", "1..*", "1", null);
        VpStyleUtil.connectAssoc(dm, d, f, nguoiChoi, v(nguoiChoi), khoDo, v(khoDo), "sở hữu", "1", "1", null);
        VpStyleUtil.connectAssoc(dm, d, f, khoDo, v(khoDo), vatPham, v(vatPham), "chứa", "1", "0..*", null);

        // Package 2: Tuan tra
        IPackage pkgPatrol = VpStyleUtil.makePackage(f, "Cụm Tuần tra");
        IDiagramElement pkgPatrolUI = VpStyleUtil.place(dm, d, pkgPatrol, 25, 360, 560, 385, VpStyleUtil.FILL_SOFT_BLUE);

        IClass lichTruc = cls(dm, d, pkgPatrol, pkgPatrolUI, f, "LichTrucNgay", null, 45, 415, 220, 82, VpStyleUtil.FILL_WHITE,
                new String[]{"+ currentDay: int", "+ timeOfDay: float"});
        IClass vuAnNho = cls(dm, d, pkgPatrol, pkgPatrolUI, f, "VuAnNho", null, 330, 415, 235, 98, VpStyleUtil.FILL_WHITE,
                new String[]{"+ subType: 6 loại", "+ rewardReputation: int", "+ state: Active/Done"});
        IClass nghiPham = cls(dm, d, pkgPatrol, pkgPatrolUI, f, "NghiPham", null, 330, 580, 235, 115, VpStyleUtil.FILL_WHITE,
                new String[]{"+ npcName: string", "+ state: NpcState", "+ guilt: int", "+ isCriminal: bool"});
        IClass chuyenAnLon = cls(dm, d, pkgPatrol, pkgPatrolUI, f, "ChuyenAnLon", null, 45, 585, 220, 100, VpStyleUtil.FILL_WHITE,
                new String[]{"+ bossMode: Known/Unknown", "+ activeNodes: Node[]", "+ minLoop: int"});

        VpStyleUtil.connectAssoc(dm, d, f, lichTruc, v(lichTruc), vuAnNho, v(vuAnNho), "lập lịch", "1", "0..*", null);
        VpStyleUtil.connectAssoc(dm, d, f, vuAnNho, v(vuAnNho), nghiPham, v(nghiPham), "liên quan", "0..*", "0..*", null);
        VpStyleUtil.connectAssoc(dm, d, f, chuyenAnLon, v(chuyenAnLon), nghiPham, v(nghiPham), "đối tượng nút", "0..1", "1..*", null);

        // Package 3: Chuyen an & Tham van AI
        IPackage pkgAi = VpStyleUtil.makePackage(f, "Cụm Chuyên án & Thẩm vấn AI");
        IDiagramElement pkgAiUI = VpStyleUtil.place(dm, d, pkgAi, 645, 25, 650, 720, VpStyleUtil.FILL_SOFT_AMBER);

        IClass hoSoChuyenAn = cls(dm, d, pkgAi, pkgAiUI, f, "HoSoChuyenAnAI", null, 675, 78, 260, 88, VpStyleUtil.FILL_WHITE,
                new String[]{"+ caseTitle: string", "+ progressionRules"});
        IClass hoSoNpc = cls(dm, d, pkgAi, pkgAiUI, f, "HoSoNPC", null, 1010, 78, 260, 98, VpStyleUtil.FILL_WHITE,
                new String[]{"+ displayName: string", "+ occupation / speechStyle", "+ knowledge[]"});
        IClass tinhTiet = cls(dm, d, pkgAi, pkgAiUI, f, "TinhTietBiMat", null, 675, 225, 260, 88, VpStyleUtil.FILL_WHITE,
                new String[]{"+ factTitle: string", "+ category / keywords"});
        IClass vatChung = cls(dm, d, pkgAi, pkgAiUI, f, "VatChung", null, 1010, 225, 260, 88, VpStyleUtil.FILL_WHITE,
                new String[]{"+ evidenceTitle: string", "+ relatedFacts[]"});
        IClass thoaThuan = cls(dm, d, pkgAi, pkgAiUI, f, "ThoaThuan", null, 1010, 385, 260, 88, VpStyleUtil.FILL_WHITE,
                new String[]{"+ dealTitle: string", "+ benefitType: Money/..."});
        IClass tienTrinh = cls(dm, d, pkgAi, pkgAiUI, f, "TienTrinhPhien", null, 675, 385, 260, 108, VpStyleUtil.FILL_SOFT_GREEN,
                new String[]{"+ turnNumber: int", "+ disclosedFacts", "+ dealStates / npcStates"});
        IClass kyUc = cls(dm, d, pkgAi, pkgAiUI, f, "KyUcHoiThoai", null, 675, 580, 260, 98, VpStyleUtil.FILL_WHITE,
                new String[]{"+ turnId: int", "+ content / importance"});
        IClass loiKhai = cls(dm, d, pkgAi, pkgAiUI, f, "LoiKhai", null, 1010, 580, 260, 98, VpStyleUtil.FILL_WHITE,
                new String[]{"+ claimText: string", "+ truthStatus / retracted"});

        VpStyleUtil.connectAssoc(dm, d, f, chuyenAnLon, v(chuyenAnLon), hoSoChuyenAn, v(hoSoChuyenAn), "liên kết AI", "0..1", "0..1", null);
        VpStyleUtil.connectAssoc(dm, d, f, vatPham, v(vatPham), vatChung, v(vatChung), "ánh xạ clueId", "0..*", "0..1", null);
        VpStyleUtil.connectAssoc(dm, d, f, hoSoChuyenAn, v(hoSoChuyenAn), hoSoNpc, v(hoSoNpc), "gồm", "1", "1..*", null);
        VpStyleUtil.connectAssoc(dm, d, f, hoSoChuyenAn, v(hoSoChuyenAn), tinhTiet, v(tinhTiet), "chứa", "1", "1..*", null);
        VpStyleUtil.connectAssoc(dm, d, f, hoSoChuyenAn, v(hoSoChuyenAn), vatChung, v(vatChung), "gồm", "1", "0..*", null);
        VpStyleUtil.connectAssoc(dm, d, f, hoSoNpc, v(hoSoNpc), thoaThuan, v(thoaThuan), "đàm phán", "1", "0..*", null);
        VpStyleUtil.connectAssoc(dm, d, f, tienTrinh, v(tienTrinh), hoSoChuyenAn, v(hoSoChuyenAn), "theo dõi", "0..*", "1", null);
        VpStyleUtil.connectAssoc(dm, d, f, tienTrinh, v(tienTrinh), kyUc, v(kyUc), "ghi", "1", "0..*", null);
        VpStyleUtil.connectAssoc(dm, d, f, tienTrinh, v(tienTrinh), loiKhai, v(loiKhai), "lưu vết", "1", "0..*", null);

        return d;
    }

    // -------------------------------------------------------------------------
    // 2) Hinh_3_7_LopThucThe_Runtime (Deployment/Runtime Entity Classes)
    // -------------------------------------------------------------------------
    public static IClassDiagramUIModel buildRuntimeEntities(DiagramManager dm, IModelElementFactory f) {
        IClassDiagramUIModel d = (IClassDiagramUIModel) dm.createDiagram(DiagramManager.DIAGRAM_TYPE_CLASS_DIAGRAM);
        d.setName("Hinh_3_7_LopThucThe_Runtime");
        VpStyleUtil.configureDiagramDefaults(d, true);

        // Group 1: NetworkBehaviour
        IPackage pkgNet = VpStyleUtil.makePackage(f, "Nhóm NetworkBehaviour (Photon Fusion v2)");
        IDiagramElement pkgNetUI = VpStyleUtil.place(dm, d, pkgNet, 25, 25, 430, 740, VpStyleUtil.FILL_SOFT_BLUE);

        cls(dm, d, pkgNet, pkgNetUI, f, "Player", "NetworkBehaviour", 45, 78, 390, 155, VpStyleUtil.FILL_WHITE,
                new String[]{"+ ClassIndex: int", "+ PlayerNick: NetworkString<_32>", "+ NetMana: float", "+ IsCarrying: NetworkBool", "+ IsTalking: NetworkBool", "+ VehicleId: NetworkId"});
        IClass npc = cls(dm, d, pkgNet, pkgNetUI, f, "Npc", "NetworkBehaviour", 45, 255, 390, 165, VpStyleUtil.FILL_WHITE,
                new String[]{"+ NpcID: NetworkString<_32>", "+ State: NpcState", "+ IsCriminal: NetworkBool", "+ Guilt: int / Bravery: float", "+ CarrierId: NetworkId", "+ ForcedSurrender / IsStunned"});
        cls(dm, d, pkgNet, pkgNetUI, f, "EvidenceItem & ClueObject", "NetworkBehaviour", 45, 442, 390, 125, VpStyleUtil.FILL_WHITE,
                new String[]{"+ NetId / ClueId: NetworkString<_32>", "+ NetDisplayName: NetworkString<_64>", "+ OwnerNpc: NetworkId"});
        cls(dm, d, pkgNet, pkgNetUI, f, "Building & Vehicle", "NetworkBehaviour", 45, 590, 390, 125, VpStyleUtil.FILL_WHITE,
                new String[]{"+ Building: Inspectable, Robbed", "+ Vehicle: DriverId, Fuel, ParkedPos"});

        // Group 2: ScriptableObject
        IPackage pkgSo = VpStyleUtil.makePackage(f, "Nhóm ScriptableObject (Cấu hình tĩnh)");
        IDiagramElement pkgSoUI = VpStyleUtil.place(dm, d, pkgSo, 505, 25, 430, 740, VpStyleUtil.FILL_SOFT_AMBER);

        IClass majorData = cls(dm, d, pkgSo, pkgSoUI, f, "MajorCaseData", "ScriptableObject", 525, 78, 390, 130, VpStyleUtil.FILL_WHITE,
                new String[]{"+ kind: MajorNodeKind", "+ requires / reveals: List<string>", "+ aiChat: bool / aiProfileId: string", "+ completeOnFactIds: List<string>"});
        cls(dm, d, pkgSo, pkgSoUI, f, "MinorCaseData", "ScriptableObject", 525, 228, 390, 110, VpStyleUtil.FILL_WHITE,
                new String[]{"+ subType: MinorCaseSubType (6)", "+ rewardReputation: int", "+ district / scaleWithPlayers"});
        IClass caseDef = cls(dm, d, pkgSo, pkgSoUI, f, "CaseDefinitionSO", "GameDataSO", 525, 360, 390, 122, VpStyleUtil.FILL_WHITE,
                new String[]{"+ caseTitle: string", "+ npcs: List<NPCProfileSO>", "+ facts / evidence / deals", "+ progression: List<ProgressionRuleData>"});
        IClass npcProf = cls(dm, d, pkgSo, pkgSoUI, f, "NPCProfileSO", "GameDataSO", 525, 504, 390, 108, VpStyleUtil.FILL_WHITE,
                new String[]{"+ displayName / speechStyle", "+ selfPronoun / playerPronoun", "+ knowledge / availableDeals"});
        IClass factEvDeal = cls(dm, d, pkgSo, pkgSoUI, f, "CaseFactSO / EvidenceSO / DealSO", "GameDataSO", 525, 634, 390, 108, VpStyleUtil.FILL_WHITE,
                new String[]{"+ CaseFactSO: content, keywords", "+ EvidenceSO: relatedFacts[]", "+ DealSO: benefitType, authorizedFacts"});

        // Group 3: Pure C# Runtime State
        IPackage pkgRt = VpStyleUtil.makePackage(f, "Nhóm Trạng thái Phiên C# thuần (Host RAM / JSON)");
        IDiagramElement pkgRtUI = VpStyleUtil.place(dm, d, pkgRt, 985, 25, 425, 740, VpStyleUtil.FILL_SOFT_GREEN);

        IClass caseState = cls(dm, d, pkgRt, pkgRtUI, f, "CaseState", "Runtime C#", 1005, 78, 385, 138, VpStyleUtil.FILL_WHITE,
                new String[]{"+ CaseId / SaveGameId: string", "+ NPCStates: Dict<string, NPCState>", "+ EvidenceStates / DealStates", "+ PlayerCurrency: int"});
        IClass npcState = cls(dm, d, pkgRt, pkgRtUI, f, "NPCState", "Runtime C#", 1005, 245, 385, 132, VpStyleUtil.FILL_WHITE,
                new String[]{"+ NPCId: string / Fear, Trust: float", "+ DisclosedFactLevels: Dict", "+ PresentedEvidenceIds: HashSet", "+ ActionRepetitionCounters: Dict"});
        IClass dealState = cls(dm, d, pkgRt, pkgRtUI, f, "DealState & SessionState", "Runtime C#", 1005, 405, 385, 125, VpStyleUtil.FILL_WHITE,
                new String[]{"+ DealState: Status, AgreedPrice", "+ IsPaymentProcessed, IsFulfilled", "+ InterrogationSessionState: TurnNumber"});
        IClass records = cls(dm, d, pkgRt, pkgRtUI, f, "MemoryRecord & TestimonyRecord", "Runtime C#", 1005, 558, 385, 155, VpStyleUtil.FILL_WHITE,
                new String[]{"+ MemoryRecord: TurnId, Content, Importance", "+ RelatedFactIds / RelatedEvidenceIds", "+ TestimonyRecord: ClaimText", "+ InternalTruthStatus / IsRetracted"});

        // Cross-tier links
        VpStyleUtil.connectDependency(dm, d, f, npc, v(npc), npcProf, v(npcProf), "aiProfileId", null);
        VpStyleUtil.connectDependency(dm, d, f, majorData, v(majorData), caseDef, v(caseDef), "liên kết chuyên án AI", null);
        VpStyleUtil.connectAssoc(dm, d, f, caseDef, v(caseDef), npcProf, v(npcProf), null, "1", "1..*", null);
        VpStyleUtil.connectAssoc(dm, d, f, npcProf, v(npcProf), factEvDeal, v(factEvDeal), null, "1", "0..*", null);
        VpStyleUtil.connectAssoc(dm, d, f, caseState, v(caseState), caseDef, v(caseDef), "khởi tạo từ", "0..*", "1", null);
        VpStyleUtil.connectAssoc(dm, d, f, caseState, v(caseState), npcState, v(npcState), "quản lý", "1", "1..*", null);
        VpStyleUtil.connectAssoc(dm, d, f, caseState, v(caseState), dealState, v(dealState), null, "1", "0..*", null);
        VpStyleUtil.connectAssoc(dm, d, f, caseState, v(caseState), records, v(records), "lưu vết", "1", "0..*", null);

        return d;
    }

    // -------------------------------------------------------------------------
    // 3) Hinh_3_10_LopThietKe_ThamVanAI (Detailed Design Classes for AI Module)
    // -------------------------------------------------------------------------
    public static IClassDiagramUIModel buildAiDesignClasses(DiagramManager dm, IModelElementFactory f) {
        IClassDiagramUIModel d = (IClassDiagramUIModel) dm.createDiagram(DiagramManager.DIAGRAM_TYPE_CLASS_DIAGRAM);
        d.setName("Hinh_3_10_LopThietKe_ThamVanAI");
        VpStyleUtil.configureDiagramDefaults(d, true);

        // Bridge layer
        IPackage pkgBridge = VpStyleUtil.makePackage(f, "Tầng Cầu nối Tích hợp");
        IDiagramElement pkgBridgeUI = VpStyleUtil.place(dm, d, pkgBridge, 25, 25, 445, 345, VpStyleUtil.FILL_SOFT_AMBER);

        IClass bridge = clsOps(dm, d, pkgBridge, pkgBridgeUI, f, "InterrogationGameBridge", "MonoBehaviour", 45, 78, 405, 122, VpStyleUtil.FILL_WHITE,
                new String[]{"- runner: InterrogationSessionRunner"},
                new String[]{"+ OnNpcInterrogationStarted(Npc, Player)", "+ OnAsyncAiTurnRequested(...)", "+ OnAiDealAccepted(Npc, Player, string)"});
        IClass runner = clsOps(dm, d, pkgBridge, pkgBridgeUI, f, "InterrogationSessionRunner", "MonoBehaviour", 45, 222, 405, 128, VpStyleUtil.FILL_WHITE,
                new String[]{"+ caseDefinition: CaseDefinitionSO", "+ useLiveEmbeddings / fallbackToKeyword"},
                new String[]{"+ LoadCaseAsync(CaseDefinitionSO, string)", "+ ExecuteTurnAsync(...): Task<AiTurnOutcome>"});

        // Contracts & Transport
        IPackage pkgIf = VpStyleUtil.makePackage(f, "Hợp đồng Giao diện & LM Studio Transport");
        IDiagramElement pkgIfUI = VpStyleUtil.place(dm, d, pkgIf, 25, 405, 445, 360, VpStyleUtil.FILL_LIGHT_GRAY);

        IClass iChat = clsOps(dm, d, pkgIf, pkgIfUI, f, "ILlmChatClient", "Interface", 45, 458, 405, 86, VpStyleUtil.FILL_SOFT_BLUE,
                new String[]{},
                new String[]{"+ CompleteAsync(LlmRequest): Task<LlmResponse>"});
        IClass iEmb = clsOps(dm, d, pkgIf, pkgIfUI, f, "IEmbeddingProvider", "Interface", 45, 560, 405, 86, VpStyleUtil.FILL_SOFT_BLUE,
                new String[]{},
                new String[]{"+ EmbedAsync(string[]): Task<float[][]>"});
        IClass lmClients = clsOps(dm, d, pkgIf, pkgIfUI, f, "LMStudioChatClient & EmbeddingProvider", "HTTP Transport", 45, 662, 405, 88, VpStyleUtil.FILL_WHITE,
                new String[]{"- endpoint: localhost:1234"},
                new String[]{"+ CompleteAsync(...) / EmbedAsync(...)"});

        // Domain Core (Game.Interrogation)
        IPackage pkgCore = VpStyleUtil.makePackage(f, "Lõi Nghiệp vụ Thẩm vấn AI (Game.Interrogation - Pure C#)");
        IDiagramElement pkgCoreUI = VpStyleUtil.place(dm, d, pkgCore, 535, 25, 895, 740, VpStyleUtil.FILL_SOFT_GREEN);

        IClass coord = clsOps(dm, d, pkgCore, pkgCoreUI, f, "InterrogationTurnCoordinator", null, 560, 78, 415, 155, VpStyleUtil.FILL_WHITE,
                new String[]{"- _busyNpcIds: HashSet<string>", "- _saveRepository: CaseSaveRepository"},
                new String[]{"+ ExecuteTurnAsync(TurnInput): Task<TurnResult>", "+ EvaluateNegotiation(...): DealDirective", "+ RollbackToSnapshot(CaseState)"});

        IClass intent = clsOps(dm, d, pkgCore, pkgCoreUI, f, "IntentAnalyzer", null, 1025, 78, 385, 110, VpStyleUtil.FILL_WHITE,
                new String[]{"- _chatClient: ILlmChatClient"},
                new String[]{"+ AnalyzeAsync(string, deals): IntentResult"});

        IClass rag = clsOps(dm, d, pkgCore, pkgCoreUI, f, "HybridRAGService", null, 1025, 210, 385, 130, VpStyleUtil.FILL_WHITE,
                new String[]{"- _vectorStore: InMemoryVectorStore", "- _bm25: BM25Index / _rrf: HybridFusionRanker"},
                new String[]{"+ RetrieveAsync(query, k): List<KnowledgeChunk>"});

        IClass disc = clsOps(dm, d, pkgCore, pkgCoreUI, f, "DisclosureEngine", "Fail-Closed", 560, 265, 415, 108, VpStyleUtil.FILL_WHITE,
                new String[]{"- defaultPolicy: DefaultDeny"},
                new String[]{"+ Authorize(chunks, NPCState, CaseState): List<Claim>"});

        IClass stratCtx = clsOps(dm, d, pkgCore, pkgCoreUI, f, "StrategyDirector & ActorContextBuilder", null, 560, 405, 415, 120, VpStyleUtil.FILL_WHITE,
                new String[]{},
                new String[]{"+ Decide(intent, NPCState): DialogueStrategy", "+ Build(profile, allowedClaims, deal): ActorPrompt"});

        IClass actorSvc = clsOps(dm, d, pkgCore, pkgCoreUI, f, "NPCActorService", null, 1025, 370, 385, 112, VpStyleUtil.FILL_WHITE,
                new String[]{"- _chatClient: ILlmChatClient"},
                new String[]{"+ GenerateReplyAsync(ActorPrompt): Task<string>"});

        IClass guard = clsOps(dm, d, pkgCore, pkgCoreUI, f, "ResponseGuard", "Deterministic", 1025, 515, 385, 110, VpStyleUtil.FILL_WHITE,
                new String[]{},
                new String[]{"+ ValidateAndSanitize(raw, allowedClaims): GuardResult"});

        IClass repo = clsOps(dm, d, pkgCore, pkgCoreUI, f, "CaseSaveRepository", null, 560, 560, 415, 122, VpStyleUtil.FILL_WHITE,
                new String[]{"- _activeCaseState: CaseState"},
                new String[]{"+ CreateSnapshot(): CaseState", "+ CommitTurn(CaseState, MemoryRecord, TestimonyRecord)"});

        // Relationships
        VpStyleUtil.connectDependency(dm, d, f, bridge, v(bridge), runner, v(runner), "gọi qua", null);
        VpStyleUtil.connectDependency(dm, d, f, runner, v(runner), coord, v(coord), "ExecuteTurnAsync", null);
        VpStyleUtil.connectRealization(dm, d, f, lmClients, v(lmClients), iChat, v(iChat), null);
        VpStyleUtil.connectRealization(dm, d, f, lmClients, v(lmClients), iEmb, v(iEmb), null);

        VpStyleUtil.connectAssoc(dm, d, f, coord, v(coord), intent, v(intent), "1) Call 1", "1", "1", null);
        VpStyleUtil.connectAssoc(dm, d, f, coord, v(coord), rag, v(rag), "2) Retrieve", "1", "1", null);
        VpStyleUtil.connectAssoc(dm, d, f, coord, v(coord), disc, v(disc), "3) Authorize", "1", "1", null);
        VpStyleUtil.connectAssoc(dm, d, f, coord, v(coord), stratCtx, v(stratCtx), "4) Build", "1", "1", null);
        VpStyleUtil.connectAssoc(dm, d, f, coord, v(coord), actorSvc, v(actorSvc), "5) Call 2", "1", "1", null);
        VpStyleUtil.connectAssoc(dm, d, f, coord, v(coord), guard, v(guard), "6) Sanitize", "1", "1", null);
        VpStyleUtil.connectAssoc(dm, d, f, coord, v(coord), repo, v(repo), "7) Save/Rollback", "1", "1", null);

        VpStyleUtil.connectDependency(dm, d, f, intent, v(intent), iChat, v(iChat), "uses", null);
        VpStyleUtil.connectDependency(dm, d, f, actorSvc, v(actorSvc), iChat, v(iChat), "uses", null);
        VpStyleUtil.connectDependency(dm, d, f, rag, v(rag), iEmb, v(iEmb), "uses (optional)", null);

        return d;
    }

    private static IClass cls(DiagramManager dm, IClassDiagramUIModel d, IPackage pkg, IDiagramElement pkgUI,
                              IModelElementFactory f, String name, String stereotype,
                              int x, int y, int w, int h, java.awt.Color fill, String[] attrs) {
        return clsOps(dm, d, pkg, pkgUI, f, name, stereotype, x, y, w, h, fill, attrs, new String[0]);
    }

    private static IClass clsOps(DiagramManager dm, IClassDiagramUIModel d, IPackage pkg, IDiagramElement pkgUI,
                                 IModelElementFactory f, String name, String stereotype,
                                 int x, int y, int w, int h, java.awt.Color fill, String[] attrs, String[] ops) {
        IClass c = VpStyleUtil.makeClass(pkg, f, name, stereotype);
        for (String a : attrs) {
            VpStyleUtil.addAttr(c, a);
        }
        for (String o : ops) {
            VpStyleUtil.addOp(c, o);
        }
        IDiagramElement el = VpStyleUtil.placeChild(dm, d, pkgUI, c, x, y, w, h, fill);
        VpStyleUtil.styleClassUI(el);
        return c;
    }

    private static IDiagramElement v(IClass c) {
        return c.getMasterView();
    }
}
