package com.patrolline.vp;

import com.vp.plugin.DiagramManager;
import com.vp.plugin.diagram.IComponentDiagramUIModel;
import com.vp.plugin.diagram.IDiagramElement;
import com.vp.plugin.model.IComponent;
import com.vp.plugin.model.IPackage;
import com.vp.plugin.model.factory.IModelElementFactory;

public final class ComponentDiagramBuilder {

    private ComponentDiagramBuilder() {}

    public static IComponentDiagramUIModel buildFiveLayerArch(DiagramManager dm, IModelElementFactory f) {
        IComponentDiagramUIModel d = (IComponentDiagramUIModel) dm.createDiagram(DiagramManager.DIAGRAM_TYPE_COMPONENT_DIAGRAM);
        d.setName("Hinh_3_5_KienTruc_5Tang_PatrolLine");
        VpStyleUtil.configureDiagramDefaults(d, true);

        // Extra vertical spacing inside each package so package header label never collides with components
        IPackage l1 = VpStyleUtil.makePackage(f, "Tầng 1: Trình diễn & Nhập liệu (uGUI / TextMeshPro)");
        IDiagramElement l1UI = VpStyleUtil.place(dm, d, l1, 40, 25, 1140, 125, VpStyleUtil.FILL_LIGHT_GRAY);
        IComponent cHud = addComp(dm, d, l1, l1UI, f, "GameUI / PlayerUI / LobbyUI", 65, 72, 315, 58);
        IComponent cCaseHud = addComp(dm, d, l1, l1UI, f, "MinorCaseHUD / MajorCaseHUD / WinUI", 425, 72, 345, 58);
        IComponent cAiUi = addComp(dm, d, l1, l1UI, f, "InterrogationGameCanvasUI", 815, 72, 340, 58);

        IPackage l2 = VpStyleUtil.makePackage(f, "Tầng 2: Lối chơi & Đồng bộ Mạng Host-authoritative (Assembly-CSharp / Photon Fusion v2)");
        IDiagramElement l2UI = VpStyleUtil.place(dm, d, l2, 40, 200, 1140, 130, VpStyleUtil.FILL_SOFT_BLUE);
        IComponent cPlayer = addComp(dm, d, l2, l2UI, f, "Player / PlayerInventory / PlayerRegistry", 65, 250, 315, 60);
        IComponent cNpc = addComp(dm, d, l2, l2UI, f, "Npc / Building / Vehicle / MapMarkers", 425, 250, 345, 60);
        IComponent cCaseSys = addComp(dm, d, l2, l2UI, f, "GameManager / MajorCaseSystem / MinorCaseSystem", 815, 250, 340, 60);

        IPackage l3 = VpStyleUtil.makePackage(f, "Tầng 3: Cầu nối Tích hợp (Integration Bridge)");
        IDiagramElement l3UI = VpStyleUtil.place(dm, d, l3, 40, 380, 1140, 120, VpStyleUtil.FILL_SOFT_AMBER);
        IComponent cBridge = addComp(dm, d, l3, l3UI, f, "InterrogationGameBridge (Assembly-CSharp)", 150, 428, 390, 56);
        IComponent cRunner = addComp(dm, d, l3, l3UI, f, "InterrogationSessionRunner (Game.Interrogation)", 650, 428, 410, 56);

        IPackage l4 = VpStyleUtil.makePackage(f, "Tầng 4: Nghiệp vụ Điều tra & Điều phối AI (Game.Interrogation - Pure C#)");
        IDiagramElement l4UI = VpStyleUtil.place(dm, d, l4, 40, 550, 1140, 150, VpStyleUtil.FILL_SOFT_GREEN);
        IComponent cCoord = addComp(dm, d, l4, l4UI, f, "InterrogationTurnCoordinator\n(7 bước + Rollback)", 65, 600, 250, 74);
        IComponent cIntent = addComp(dm, d, l4, l4UI, f, "IntentAnalyzer (Call 1)\n& StrategyDirector", 345, 600, 240, 74);
        IComponent cRag = addComp(dm, d, l4, l4UI, f, "HybridRAGService\n(VectorStore + BM25 + RRF)", 615, 600, 265, 74);
        IComponent cGuard = addComp(dm, d, l4, l4UI, f, "DisclosureEngine (Fail-Closed)\nNPCActorService & ResponseGuard", 905, 600, 250, 74);

        IPackage l5 = VpStyleUtil.makePackage(f, "Tầng 5: Dữ liệu Cấu hình & Hạ tầng Dịch vụ Ngoài");
        IDiagramElement l5UI = VpStyleUtil.place(dm, d, l5, 40, 750, 1140, 130, VpStyleUtil.FILL_LIGHT_GRAY);
        IComponent cSo = addComp(dm, d, l5, l5UI, f, "ScriptableObjects (CaseDefinitionSO,\nMajorCaseData, MinorCaseData)", 65, 798, 300, 62);
        IComponent cPrompts = addComp(dm, d, l5, l5UI, f, "Prompts/*.txt & CaseSaveRepository\n(JSON Local Storage)", 395, 798, 275, 62);
        IComponent cPhoton = addComp(dm, d, l5, l5UI, f, "Photon Cloud / Fusion v2", 700, 798, 215, 62);
        IComponent cLm = addComp(dm, d, l5, l5UI, f, "LM Studio Server\n(localhost:1234)", 940, 798, 215, 62);

        // Dependencies cleanly connecting components
        VpStyleUtil.connectDependency(dm, d, f, cHud, el(cHud), cPlayer, el(cPlayer), "Input / HUD", null);
        VpStyleUtil.connectDependency(dm, d, f, cCaseHud, el(cCaseHud), cCaseSys, el(cCaseSys), "Rpc HUD", null);
        VpStyleUtil.connectDependency(dm, d, f, cAiUi, el(cAiUi), cPlayer, el(cPlayer), "Rpc_AiTurn", null);

        VpStyleUtil.connectDependency(dm, d, f, cPlayer, el(cPlayer), cBridge, el(cBridge), "Events", null);
        VpStyleUtil.connectDependency(dm, d, f, cNpc, el(cNpc), cBridge, el(cBridge), null, null);
        VpStyleUtil.connectDependency(dm, d, f, cCaseSys, el(cCaseSys), cBridge, el(cBridge), "Node / Clue", null);
        VpStyleUtil.connectDependency(dm, d, f, cBridge, el(cBridge), cRunner, el(cRunner), "SubmitTurn", null);
        VpStyleUtil.connectDependency(dm, d, f, cRunner, el(cRunner), cCoord, el(cCoord), "ExecuteTurnAsync", null);

        VpStyleUtil.connectDependency(dm, d, f, cCoord, el(cCoord), cIntent, el(cIntent), null, null);
        VpStyleUtil.connectDependency(dm, d, f, cCoord, el(cCoord), cSo, el(cSo), null, null);
        VpStyleUtil.connectDependency(dm, d, f, cRag, el(cRag), cPrompts, el(cPrompts), null, null);
        VpStyleUtil.connectDependency(dm, d, f, cCaseSys, el(cCaseSys), cPhoton, el(cPhoton), "State Sync", null);
        VpStyleUtil.connectDependency(dm, d, f, cGuard, el(cGuard), cLm, el(cLm), "HTTP / JSON", null);

        return d;
    }

    private static IComponent addComp(DiagramManager dm, IComponentDiagramUIModel d, IPackage pkg, IDiagramElement pkgUI,
                                      IModelElementFactory f, String name, int x, int y, int w, int h) {
        IComponent c = f.createComponent();
        c.setName(name);
        pkg.addChild(c);
        VpStyleUtil.placeChild(dm, d, pkgUI, c, x, y, w, h, VpStyleUtil.FILL_WHITE);
        return c;
    }

    private static IDiagramElement el(IComponent c) {
        return c.getMasterView();
    }
}
