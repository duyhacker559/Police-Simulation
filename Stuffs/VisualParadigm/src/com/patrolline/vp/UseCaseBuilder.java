package com.patrolline.vp;

import com.vp.plugin.DiagramManager;
import com.vp.plugin.diagram.IDiagramElement;
import com.vp.plugin.diagram.IUseCaseDiagramUIModel;
import com.vp.plugin.diagram.shape.IUseCaseUIModel;
import com.vp.plugin.model.IActor;
import com.vp.plugin.model.IAssociation;
import com.vp.plugin.model.IExtend;
import com.vp.plugin.model.IGeneralization;
import com.vp.plugin.model.IInclude;
import com.vp.plugin.model.IModelElement;
import com.vp.plugin.model.ISystem;
import com.vp.plugin.model.IUseCase;
import com.vp.plugin.model.factory.IModelElementFactory;

public final class UseCaseBuilder {

    private UseCaseBuilder() {}

    public static IUseCaseDiagramUIModel build(DiagramManager dm, IModelElementFactory f) {
        IUseCaseDiagramUIModel d = (IUseCaseDiagramUIModel) dm.createDiagram(DiagramManager.DIAGRAM_TYPE_USE_CASE_DIAGRAM);
        d.setName("Hinh_3_1_UseCase_TongQuan");
        VpStyleUtil.configureDiagramDefaults(d, false);
        d.setShowUseCaseExtensionPoint(false);
        d.setShowExtendCondition(false);

        // Actors
        IActor client = f.createActor();
        client.setName("Người chơi (Client)");
        IDiagramElement clientUI = VpStyleUtil.place(dm, d, client, 50, 195, 50, 70, VpStyleUtil.FILL_SOFT_BLUE);

        IActor host = f.createActor();
        host.setName("Chủ phòng (Host)");
        IDiagramElement hostUI = VpStyleUtil.place(dm, d, host, 50, 395, 50, 70, VpStyleUtil.FILL_SOFT_BLUE);

        IActor dev = f.createActor();
        dev.setName("Nhà phát triển / Kiểm thử");
        IDiagramElement devUI = VpStyleUtil.place(dm, d, dev, 50, 575, 50, 70, VpStyleUtil.FILL_SOFT_BLUE);

        IActor photon = f.createActor();
        photon.setName("Photon Cloud");
        IDiagramElement photonUI = VpStyleUtil.place(dm, d, photon, 1085, 130, 50, 70, VpStyleUtil.FILL_LIGHT_GRAY);

        IActor lmStudio = f.createActor();
        lmStudio.setName("LM Studio Server");
        IDiagramElement lmStudioUI = VpStyleUtil.place(dm, d, lmStudio, 1085, 435, 50, 70, VpStyleUtil.FILL_LIGHT_GRAY);

        // Host inherits Client
        IGeneralization gen = f.createGeneralization();
        gen.setFrom(host);
        gen.setTo(client);
        VpStyleUtil.styleConnector(dm.createConnector(d, gen, hostUI, clientUI, null), false);

        // System Boundary
        ISystem sys = f.createSystem();
        sys.setName("Hệ thống Patrol Line");
        IDiagramElement sysUI = VpStyleUtil.place(dm, d, sys, 225, 30, 780, 665, VpStyleUtil.FILL_LIGHT_GRAY);

        // Use Cases inside system
        IDiagramElement uc1UI = placeUc(dm, d, sysUI, sys, "UC-01: Tạo / tham gia phòng Co-op & chọn lớp", 265, 75, 305, 56);
        IUseCase uc1 = (IUseCase) uc1UI.getModelElement();

        IDiagramElement uc5UI = placeUc(dm, d, sysUI, sys, "UC-05: Tuần tra, di chuyển & chiến đấu 2D", 265, 165, 305, 56);
        IUseCase uc5 = (IUseCase) uc5UI.getModelElement();

        IDiagramElement uc2UI = placeUc(dm, d, sysUI, sys, "UC-02: Tiếp nhận & xử lý 6 loại vụ án nhỏ", 265, 255, 305, 56);
        IUseCase uc2 = (IUseCase) uc2UI.getModelElement();

        IDiagramElement uc6UI = placeUc(dm, d, sysUI, sys, "UC-06: Điều tra đầu mối & phá chuyên án lớn", 265, 345, 305, 56);
        IUseCase uc6 = (IUseCase) uc6UI.getModelElement();

        IDiagramElement uc3UI = placeUc(dm, d, sysUI, sys, "UC-03: Thẩm vấn AI tiếng Việt, vật chứng & đàm phán", 255, 440, 325, 62);
        IUseCase uc3 = (IUseCase) uc3UI.getModelElement();

        IDiagramElement uc6ExtUI = placeUc(dm, d, sysUI, sys, "Bỏ phiếu tiếp tục / kết thúc phiên chơi", 680, 305, 290, 56);
        IUseCase uc6Ext = (IUseCase) uc6ExtUI.getModelElement();

        IDiagramElement uc3IncUI = placeUc(dm, d, sysUI, sys, "Truy xuất Hybrid RAG & cổng DisclosureEngine", 680, 440, 290, 60);
        IUseCase uc3Inc = (IUseCase) uc3IncUI.getModelElement();

        IDiagramElement uc4UI = placeUc(dm, d, sysUI, sys, "UC-04: Biên soạn & kiểm định hồ sơ chuyên án", 265, 575, 305, 56);
        IUseCase uc4 = (IUseCase) uc4UI.getModelElement();

        IDiagramElement uc7UI = placeUc(dm, d, sysUI, sys, "UC-07: Kiểm thử tự động phân hệ AI (EditMode)", 680, 575, 290, 56);
        IUseCase uc7 = (IUseCase) uc7UI.getModelElement();

        // Associations
        link(dm, d, f, client, clientUI, uc1, uc1UI);
        link(dm, d, f, client, clientUI, uc5, uc5UI);
        link(dm, d, f, client, clientUI, uc2, uc2UI);
        link(dm, d, f, client, clientUI, uc6, uc6UI);
        link(dm, d, f, client, clientUI, uc3, uc3UI);

        link(dm, d, f, host, hostUI, uc1, uc1UI);
        link(dm, d, f, host, hostUI, uc6, uc6UI);
        link(dm, d, f, host, hostUI, uc3, uc3UI);

        link(dm, d, f, dev, devUI, uc4, uc4UI);
        link(dm, d, f, dev, devUI, uc7, uc7UI);

        link(dm, d, f, uc1, uc1UI, photon, photonUI);
        link(dm, d, f, uc5, uc5UI, photon, photonUI);
        link(dm, d, f, uc3Inc, uc3IncUI, lmStudio, lmStudioUI);

        // <<include>> & <<extend>> (VP renders stereotype automatically when showStereotypes=true)
        IInclude inc = f.createInclude();
        inc.setFrom(uc3);
        inc.setTo(uc3Inc);
        VpStyleUtil.styleConnector(dm.createConnector(d, inc, uc3UI, uc3IncUI, null), false);

        IExtend ext = f.createExtend();
        ext.setFrom(uc6Ext);
        ext.setTo(uc6);
        VpStyleUtil.styleConnector(dm.createConnector(d, ext, uc6ExtUI, uc6UI, null), false);

        return d;
    }

    private static IDiagramElement placeUc(DiagramManager dm, IUseCaseDiagramUIModel d, IDiagramElement sysUI,
                                           ISystem sys, String name, int x, int y, int w, int h) {
        IUseCase uc = sys.createUseCase();
        uc.setName(name);
        IDiagramElement el = VpStyleUtil.placeChild(dm, d, sysUI, uc, x, y, w, h, VpStyleUtil.FILL_WHITE);
        if (el instanceof IUseCaseUIModel) {
            ((IUseCaseUIModel) el).setShowExtensionPoint(false);
        }
        return el;
    }

    private static void link(DiagramManager dm, IUseCaseDiagramUIModel d, IModelElementFactory f,
                             IModelElement a, IDiagramElement aUI, IModelElement b, IDiagramElement bUI) {
        IAssociation assoc = f.createAssociation();
        assoc.setFrom(a);
        assoc.setTo(b);
        VpStyleUtil.styleConnector(dm.createConnector(d, assoc, aUI, bUI, null), false);
    }
}
