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

public final class SequenceDiagramBuilder {

    private SequenceDiagramBuilder() {}

    // -------------------------------------------------------------------------
    // 1) Hinh_3_3_TuanTu_PhanTich_ThamVanAI
    // -------------------------------------------------------------------------
    public static IInteractionDiagramUIModel buildAnalysisSequence(DiagramManager dm, IModelElementFactory f) {
        IInteractionDiagramUIModel d = (IInteractionDiagramUIModel) dm.createDiagram(DiagramManager.DIAGRAM_TYPE_INTERACTION_DIAGRAM);
        d.setName("Hinh_3_3_TuanTu_PhanTich_ThamVanAI");
        VpStyleUtil.configureDiagramDefaults(d, false);
        d.setShowSequenceNumbers(true);
        d.setShowActivations(true);
        d.setAutoExtendActivations(true);
        d.setShowMessageName(true);

        int topY = 35;
        int llW = 185;
        int llH = 660;
        int[] xs = {40, 275, 510, 755, 1005};

        IInteractionLifeLine llPlayer = life(dm, d, f, "Người chơi", xs[0], topY, llW, llH);
        IInteractionLifeLine llUi = life(dm, d, f, "Giao diện Thẩm vấn", xs[1], topY, llW, llH);
        IInteractionLifeLine llHost = life(dm, d, f, "Hệ thống Host", xs[2], topY, llW, llH);
        IInteractionLifeLine llRag = life(dm, d, f, "Cổng Luật & Hybrid RAG", xs[3], topY, llW + 20, llH);
        IInteractionLifeLine llLlm = life(dm, d, f, "LM Studio Server", xs[4], topY, llW, llH);

        int[] cx = new int[5];
        for (int i = 0; i < 5; i++) {
            cx[i] = xs[i] + ((i == 3 ? llW + 20 : llW) / 2);
        }

        msgCall(dm, d, f, llPlayer, llUi, cx[0], cx[1], 115, "Nhập câu hỏi + chọn vật chứng + giá");
        msgCall(dm, d, f, llUi, llHost, cx[1], cx[2], 155, "Gửi yêu cầu thẩm vấn lên Host");
        msgSelf(dm, d, f, llHost, cx[2], 190, "Khóa lượt NPC & sao lưu ảnh chụp (Snapshot)");
        msgCall(dm, d, f, llHost, llLlm, cx[2], cx[4], 240, "LLM Lần 1: Phân tích ý định & đề nghị");
        msgReply(dm, d, f, llLlm, llHost, cx[4], cx[2], 275, "Trả 1 trong 12 ý định + giá đề xuất");
        msgCall(dm, d, f, llHost, llRag, cx[2], cx[3], 315, "Đánh giá đàm phán + Truy xuất Hybrid RAG");
        msgSelf(dm, d, f, llRag, cx[3], 350, "Cổng đóng mặc định: lọc allowedClaims");
        msgReply(dm, d, f, llRag, llHost, cx[3], cx[2], 395, "Trả tập tình tiết được phép tiết lộ");

        // alt fragment (constraint omits [] because VP adds [] automatically)
        ICombinedFragment alt = f.createCombinedFragment();
        alt.setInteractionOperator(ICombinedFragment.INTERACTION_OPERATOR_ALT);
        IInteractionOperand opOk = alt.createInteractionOperand();
        setConstraint(f, opOk, "LM Studio phản hồi hợp lệ trong 30 giây");
        IInteractionOperand opErr = alt.createInteractionOperand();
        setConstraint(f, opErr, "Lỗi kết nối / quá hạn 30 giây");

        IDiagramElement altUI = VpStyleUtil.place(dm, d, alt, 25, 425, 1180, 240, null);
        VpStyleUtil.placeChild(dm, d, altUI, opOk, 25, 447, 1180, 118, null);
        VpStyleUtil.placeChild(dm, d, altUI, opErr, 25, 565, 1180, 100, null);

        msgCall(dm, d, f, llHost, llLlm, cx[2], cx[4], 485, "LLM Lần 2: Sinh lời thoại (chỉ dùng allowedClaims)");
        msgReply(dm, d, f, llLlm, llHost, cx[4], cx[2], 520, "Lời thoại tự nhiên + Hậu kiểm + Commit nguyên tử");
        msgReply(dm, d, f, llHost, llUi, cx[2], cx[1], 550, "Đồng bộ lời thoại & mở lựa chọn thỏa thuận");

        msgSelf(dm, d, f, llHost, cx[2], 595, "Hoàn tác Snapshot (Rollback) + Mở khóa lượt");
        msgReply(dm, d, f, llHost, llUi, cx[2], cx[1], 645, "Thông báo kiểm tra LM Studio (không lưu dở)");

        return d;
    }

    // -------------------------------------------------------------------------
    // 2) Hinh_3_11_TuanTu_ThietKe_ExecuteTurn
    // -------------------------------------------------------------------------
    public static IInteractionDiagramUIModel buildDesignExecuteTurn(DiagramManager dm, IModelElementFactory f) {
        IInteractionDiagramUIModel d = (IInteractionDiagramUIModel) dm.createDiagram(DiagramManager.DIAGRAM_TYPE_INTERACTION_DIAGRAM);
        d.setName("Hinh_3_11_TuanTu_ThietKe_ExecuteTurn");
        VpStyleUtil.configureDiagramDefaults(d, false);
        d.setShowSequenceNumbers(true);
        d.setShowActivations(true);
        d.setAutoExtendActivations(true);
        d.setShowMessageName(true);

        int topY = 35;
        int llW = 160;
        int llH = 800;
        int[] xs = {25, 215, 405, 595, 795, 995, 1195, 1390};
        String[] names = {
            "Player (RPC)",
            "InterrogationGameBridge",
            "SessionRunner",
            "TurnCoordinator",
            "IntentAnalyzer (Call 1)",
            "HybridRAGService",
            "DisclosureEngine",
            "ActorService & Guard"
        };

        IInteractionLifeLine[] lls = new IInteractionLifeLine[8];
        int[] cx = new int[8];
        for (int i = 0; i < 8; i++) {
            lls[i] = life(dm, d, f, names[i], xs[i], topY, llW, llH);
            cx[i] = xs[i] + llW / 2;
        }

        msgCall(dm, d, f, lls[0], lls[1], cx[0], cx[1], 110, "Rpc_AiInterrogationTurn(npcId, msg, evId, price)");
        msgCall(dm, d, f, lls[1], lls[2], cx[1], cx[2], 145, "Kiểm tra isNodeLocked -> SubmitTurnAsync(...)");
        msgCall(dm, d, f, lls[2], lls[3], cx[2], cx[3], 180, "ExecuteTurnAsync(TurnInput)");
        msgSelf(dm, d, f, lls[3], cx[3], 215, "Bước 1: _busyNpcIds lock + preTurnSnapshot");

        msgCall(dm, d, f, lls[3], lls[4], cx[3], cx[4], 260, "Bước 2: AnalyzeAsync(msg, deals) [T=0.1]");
        msgReply(dm, d, f, lls[4], lls[3], cx[4], cx[3], 295, "IntentResult + targetDealId + proposedPrice");
        msgSelf(dm, d, f, lls[3], cx[3], 330, "Bước 3-4: ResolveEvidence + EvaluateNegotiation (Psych=0f)");

        msgCall(dm, d, f, lls[3], lls[5], cx[3], cx[5], 375, "Bước 5a: RetrieveAsync(query, k)");

        // Wide altRag box so guard text never clips
        ICombinedFragment altRag = f.createCombinedFragment();
        altRag.setInteractionOperator(ICombinedFragment.INTERACTION_OPERATOR_ALT);
        IInteractionOperand opVec = altRag.createInteractionOperand();
        setConstraint(f, opVec, "useLiveEmbeddings bật & LM Studio phản hồi");
        IInteractionOperand opBm25 = altRag.createInteractionOperand();
        setConstraint(f, opBm25, "Embedding ngoại tuyến -> hạ cấp tất định BM25");
        IDiagramElement altRagUI = VpStyleUtil.place(dm, d, altRag, 855, 395, 355, 110, null);
        VpStyleUtil.placeChild(dm, d, altRagUI, opVec, 855, 417, 355, 44, null);
        VpStyleUtil.placeChild(dm, d, altRagUI, opBm25, 855, 461, 355, 44, null);

        msgSelf(dm, d, f, lls[5], cx[5], 432, "Vector + BM25 + RRF");
        msgSelf(dm, d, f, lls[5], cx[5], 475, "Thuần BM25 tiếng Việt");
        msgReply(dm, d, f, lls[5], lls[3], cx[5], cx[3], 525, "CandidateChunks");

        msgCall(dm, d, f, lls[3], lls[6], cx[3], cx[6], 560, "Bước 5b: Authorize(chunks, NPCState, CaseState)");
        msgReply(dm, d, f, lls[6], lls[3], cx[6], cx[3], 592, "allowedClaims + authorizedCoverStory");

        msgCall(dm, d, f, lls[3], lls[7], cx[3], cx[7], 628, "Bước 6: StrategyDirector -> GenerateReplyAsync + ValidateAndSanitize");
        msgReply(dm, d, f, lls[7], lls[3], cx[7], cx[3], 662, "SanitizedReply / Throw on LLM Error");

        // alt 2: Commit vs Rollback
        ICombinedFragment altTx = f.createCombinedFragment();
        altTx.setInteractionOperator(ICombinedFragment.INTERACTION_OPERATOR_ALT);
        IInteractionOperand opCommit = altTx.createInteractionOperand();
        setConstraint(f, opCommit, "Thành công");
        IInteractionOperand opRb = altTx.createInteractionOperand();
        setConstraint(f, opRb, "Exception / Timeout 30s -> finally mở khóa _busyNpcIds");
        IDiagramElement altTxUI = VpStyleUtil.place(dm, d, altTx, 15, 682, 745, 130, null);
        VpStyleUtil.placeChild(dm, d, altTxUI, opCommit, 15, 704, 745, 54, null);
        VpStyleUtil.placeChild(dm, d, altTxUI, opRb, 15, 758, 745, 54, null);

        msgReply(dm, d, f, lls[3], lls[0], cx[3], cx[0], 736, "Bước 7: Atomic Commit -> Rpc_SyncAiInterrogation & Rpc_OfferAiMoneyDeal");
        msgReply(dm, d, f, lls[3], lls[0], cx[3], cx[0], 790, "RollbackToSnapshot(preTurnSnapshot) -> Rpc_SyncAiInterrogation(error)");

        return d;
    }

    private static IInteractionLifeLine life(DiagramManager dm, IInteractionDiagramUIModel d, IModelElementFactory f,
                                             String name, int x, int y, int w, int h) {
        IInteractionLifeLine ll = f.createInteractionLifeLine();
        ll.setName(name);
        VpStyleUtil.place(dm, d, ll, x, y, w, h, VpStyleUtil.FILL_SOFT_BLUE);
        return ll;
    }

    private static void setConstraint(IModelElementFactory f, IInteractionOperand op, String text) {
        IInteractionConstraint c = f.createInteractionConstraint();
        c.setConstraint(text);
        op.setGuard(c);
    }

    private static void msgCall(DiagramManager dm, IInteractionDiagramUIModel d, IModelElementFactory f,
                                IInteractionLifeLine from, IInteractionLifeLine to, int xFrom, int xTo, int y, String name) {
        IMessage m = f.createMessage();
        m.setName(name);
        m.setType(IMessage.TYPE_MESSAGE);
        IActionTypeCall act = f.createActionTypeCall();
        m.setActionType(act);
        m.setFrom(from);
        m.setTo(to);
        styleMsgUI(dm.createConnector(d, m, from.getMasterView(), to.getMasterView(),
                new Point[]{new Point(xFrom, y), new Point(xTo, y)}));
    }

    private static void msgReply(DiagramManager dm, IInteractionDiagramUIModel d, IModelElementFactory f,
                                 IInteractionLifeLine from, IInteractionLifeLine to, int xFrom, int xTo, int y, String name) {
        IMessage m = f.createMessage();
        m.setName(name);
        m.setType(IMessage.TYPE_MESSAGE);
        IActionTypeReturn ret = f.createActionTypeReturn();
        m.setActionType(ret);
        m.setFrom(from);
        m.setTo(to);
        styleMsgUI(dm.createConnector(d, m, from.getMasterView(), to.getMasterView(),
                new Point[]{new Point(xFrom, y), new Point(xTo, y)}));
    }

    private static void msgSelf(DiagramManager dm, IInteractionDiagramUIModel d, IModelElementFactory f,
                                IInteractionLifeLine target, int x, int y, String name) {
        IMessage m = f.createMessage();
        m.setName(name);
        m.setType(IMessage.TYPE_SELF_MESSAGE);
        IActionTypeCall act = f.createActionTypeCall();
        m.setActionType(act);
        m.setFrom(target);
        m.setTo(target);
        styleMsgUI(dm.createConnector(d, m, target.getMasterView(), target.getMasterView(), new Point[]{
            new Point(x, y), new Point(x + 42, y), new Point(x + 42, y + 24), new Point(x, y + 24)
        }));
    }

    private static void styleMsgUI(IDiagramElement el) {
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
