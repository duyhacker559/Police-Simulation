package com.patrolline.vp;

import com.vp.plugin.DiagramManager;
import com.vp.plugin.diagram.IDiagramElement;
import com.vp.plugin.diagram.IStateDiagramUIModel;
import com.vp.plugin.model.IFinalState2;
import com.vp.plugin.model.IInitialPseudoState;
import com.vp.plugin.model.IState2;
import com.vp.plugin.model.ITransition2;
import com.vp.plugin.model.factory.IModelElementFactory;

import java.awt.Point;

public final class StateDiagramBuilder {

    private StateDiagramBuilder() {}

    public static IStateDiagramUIModel buildCaseAndSessionStates(DiagramManager dm, IModelElementFactory f) {
        IStateDiagramUIModel d = (IStateDiagramUIModel) dm.createDiagram(DiagramManager.DIAGRAM_TYPE_STATE_DIAGRAM);
        d.setName("Hinh_3_4_TrangThai_ChuyenAn_ThamVan");
        VpStyleUtil.configureDiagramDefaults(d, true);

        // Left state machine: MajorCaseSystem.NodeStatus
        IInitialPseudoState mcInit = f.createInitialPseudoState();
        IDiagramElement mcInitUI = VpStyleUtil.place(dm, d, mcInit, 200, 40, 24, 24, null);

        IState2 mcLocked = state(f, "Locked\n(Chưa đủ nút requires; trả lời che đậy)");
        IDiagramElement mcLockedUI = VpStyleUtil.place(dm, d, mcLocked, 90, 125, 250, 68, VpStyleUtil.FILL_WHITE);

        IState2 mcActive = state(f, "Active\n(Mở đầu mối HUD; thu thập & thẩm vấn AI)");
        IDiagramElement mcActiveUI = VpStyleUtil.place(dm, d, mcActive, 90, 275, 250, 68, VpStyleUtil.FILL_SOFT_BLUE);

        IState2 mcDone = state(f, "Done\n(Đủ completeOnFactIds / bắt Boss; cộng uy tín)");
        IDiagramElement mcDoneUI = VpStyleUtil.place(dm, d, mcDone, 90, 430, 250, 68, VpStyleUtil.FILL_SOFT_GREEN);

        IFinalState2 mcFinal = f.createFinalState2();
        IDiagramElement mcFinalUI = VpStyleUtil.place(dm, d, mcFinal, 200, 560, 28, 28, null);

        trans(dm, d, f, mcInit, mcInitUI, mcLocked, mcLockedUI, "Node có requires", null);
        trans(dm, d, f, mcInit, mcInitUI, mcActive, mcActiveUI, "Không requires",
                VpStyleUtil.pathThrough(mcInitUI, mcActiveUI, new Point(28, 52), new Point(28, 309)));
        trans(dm, d, f, mcLocked, mcLockedUI, mcActive, mcActiveUI, "Tất cả requires = Done", null);
        trans(dm, d, f, mcActive, mcActiveUI, mcDone, mcDoneUI, "Đủ Fact / Bắt Boss", null);
        trans(dm, d, f, mcDone, mcDoneUI, mcFinal, mcFinalUI, "Cập nhật tiến trình", null);

        // Right state machine: InterrogationTurnCoordinator Transaction Lifecycle
        IInitialPseudoState txInit = f.createInitialPseudoState();
        IDiagramElement txInitUI = VpStyleUtil.place(dm, d, txInit, 595, 40, 24, 24, null);

        IState2 txIdle = state(f, "Idle\n(Sẵn sàng nhận lượt)");
        IDiagramElement txIdleUI = VpStyleUtil.place(dm, d, txIdle, 505, 125, 205, 62, VpStyleUtil.FILL_WHITE);

        IState2 txLocked = state(f, "Locked & Snapshot\n(Thêm _busyNpcIds + preTurnSnapshot)");
        IDiagramElement txLockedUI = VpStyleUtil.place(dm, d, txLocked, 815, 120, 270, 68, VpStyleUtil.FILL_SOFT_AMBER);

        IState2 txRag = state(f, "Analyzing & RAG\n(Intent Call 1 + HybridRAG + Disclosure)");
        IDiagramElement txRagUI = VpStyleUtil.place(dm, d, txRag, 815, 255, 270, 68, VpStyleUtil.FILL_SOFT_BLUE);

        IState2 txGen = state(f, "Generating & Guard\n(NPCActor Call 2 + ResponseGuard)");
        IDiagramElement txGenUI = VpStyleUtil.place(dm, d, txGen, 815, 390, 270, 68, VpStyleUtil.FILL_SOFT_BLUE);

        IState2 txCommit = state(f, "Commit (Nguyên tử)\n(Save CaseState + Rpc_SyncAi)");
        IDiagramElement txCommitUI = VpStyleUtil.place(dm, d, txCommit, 815, 525, 270, 68, VpStyleUtil.FILL_SOFT_GREEN);

        IState2 txRollback = state(f, "Rollback\n(Khôi phục Snapshot + Báo lỗi)");
        IDiagramElement txRollbackUI = VpStyleUtil.place(dm, d, txRollback, 495, 320, 225, 68, VpStyleUtil.FILL_SOFT_AMBER);

        trans(dm, d, f, txInit, txInitUI, txIdle, txIdleUI, null, null);
        trans(dm, d, f, txIdle, txIdleUI, txLocked, txLockedUI, "Nhận câu hỏi hợp lệ", null);
        trans(dm, d, f, txLocked, txLockedUI, txRag, txRagUI, "ExecuteTurnAsync", null);
        trans(dm, d, f, txRag, txRagUI, txGen, txGenUI, "Lọc allowedClaims", null);
        trans(dm, d, f, txGen, txGenUI, txCommit, txCommitUI, "Hợp lệ Guard", null);
        trans(dm, d, f, txRag, txRagUI, txRollback, txRollbackUI, "Lỗi LLM Call 1", null);
        trans(dm, d, f, txGen, txGenUI, txRollback, txRollbackUI, "Lỗi / Quá hạn 30s", null);
        trans(dm, d, f, txRollback, txRollbackUI, txIdle, txIdleUI, "finally mở khóa", null);
        trans(dm, d, f, txCommit, txCommitUI, txIdle, txIdleUI, "finally mở _busyNpcIds",
                VpStyleUtil.pathThrough(txCommitUI, txIdleUI, new Point(435, 559), new Point(435, 156)));

        return d;
    }

    public static IStateDiagramUIModel buildNpcStateMachine(DiagramManager dm, IModelElementFactory f) {
        IStateDiagramUIModel d = (IStateDiagramUIModel) dm.createDiagram(DiagramManager.DIAGRAM_TYPE_STATE_DIAGRAM);
        d.setName("Hinh_3_12_MayTrangThai_NpcState");
        VpStyleUtil.configureDiagramDefaults(d, true);

        IInitialPseudoState init = f.createInitialPseudoState();
        IDiagramElement initUI = VpStyleUtil.place(dm, d, init, 45, 92, 24, 24, null);

        IState2 idle = state(f, "Idle\n(NavMeshPlus tuần tra theo khu vực)");
        IDiagramElement idleUI = VpStyleUtil.place(dm, d, idle, 155, 65, 270, 74, VpStyleUtil.FILL_LIGHT_GRAY);

        IState2 talking = state(f, "Talking\n(Khóa di chuyển; thẩm vấn Standard / AI)");
        IDiagramElement talkingUI = VpStyleUtil.place(dm, d, talking, 610, 65, 280, 74, VpStyleUtil.FILL_SOFT_BLUE);

        IState2 fleeing = state(f, "Fleeing\n(Bỏ chạy theo tốc độ thoát thân)");
        IDiagramElement fleeingUI = VpStyleUtil.place(dm, d, fleeing, 155, 265, 270, 74, VpStyleUtil.FILL_SOFT_AMBER);

        IState2 aggro = state(f, "Aggro\n(Đánh trả Player hoặc tấn công Building)");
        IDiagramElement aggroUI = VpStyleUtil.place(dm, d, aggro, 610, 265, 280, 74, VpStyleUtil.FILL_SOFT_AMBER);

        IState2 surrender = state(f, "Surrender\n(Đầu hàng; cho phép bế qua CarrierId)");
        IDiagramElement surrenderUI = VpStyleUtil.place(dm, d, surrender, 155, 465, 270, 74, VpStyleUtil.FILL_SOFT_GREEN);

        IState2 down = state(f, "Down\n(Hết máu / bị choáng; cho phép bế [Q])");
        IDiagramElement downUI = VpStyleUtil.place(dm, d, down, 610, 465, 280, 74, VpStyleUtil.FILL_LIGHT_GRAY);

        IFinalState2 arrested = f.createFinalState2();
        arrested.setName("Npc.Arrested (DropOffZone)");
        IDiagramElement arrestedUI = VpStyleUtil.place(dm, d, arrested, 1020, 485, 32, 32, null);

        trans(dm, d, f, init, initUI, idle, idleUI, "Spawn", null);
        trans(dm, d, f, idle, idleUI, talking, talkingUI, "[E] Tương tác", null);
        trans(dm, d, f, talking, talkingUI, idle, idleUI, "Kết thúc / Rời vùng",
                VpStyleUtil.pathThrough(talkingUI, idleUI, new Point(750, 25), new Point(290, 25)));

        trans(dm, d, f, idle, idleUI, fleeing, fleeingUI, "Guilt >= ngưỡng (Bravery thấp)", null);
        trans(dm, d, f, talking, talkingUI, aggro, aggroUI, "TriggerAggroFromInterrogation()", null);
        trans(dm, d, f, talking, talkingUI, surrender, surrenderUI, "TriggerSurrenderFromInterrogation()",
                VpStyleUtil.pathThrough(talkingUI, surrenderUI, new Point(515, 102), new Point(515, 502)));

        trans(dm, d, f, aggro, aggroUI, fleeing, fleeingUI, "Hoảng loạn / Mất tinh thần", null);
        trans(dm, d, f, fleeing, fleeingUI, surrender, surrenderUI, "ForcedSurrender / Khống chế", null);
        trans(dm, d, f, fleeing, fleeingUI, down, downUI, "Bị bắn hạ / Choáng", null);
        trans(dm, d, f, aggro, aggroUI, down, downUI, "Health = 0 / Stun", null);

        trans(dm, d, f, surrender, surrenderUI, arrested, arrestedUI, "Bế [Q] -> DropOffZone",
                VpStyleUtil.pathThrough(surrenderUI, arrestedUI, new Point(290, 585), new Point(1036, 585)));
        trans(dm, d, f, down, downUI, arrested, arrestedUI, "Bế [Q] -> DropOffZone", null);

        return d;
    }

    private static IState2 state(IModelElementFactory f, String name) {
        IState2 s = f.createState2();
        s.setName(name);
        return s;
    }

    private static void trans(DiagramManager dm, IStateDiagramUIModel d, IModelElementFactory f,
                              com.vp.plugin.model.IModelElement from, IDiagramElement fromUI,
                              com.vp.plugin.model.IModelElement to, IDiagramElement toUI,
                              String name, Point[] pts) {
        ITransition2 t = f.createTransition2();
        boolean hasName = name != null && !name.isEmpty();
        if (hasName) {
            t.setName(name);
        }
        t.setFrom(from);
        t.setTo(to);
        VpStyleUtil.styleConnector(dm.createConnector(d, t, fromUI, toUI, pts), hasName);
    }
}
