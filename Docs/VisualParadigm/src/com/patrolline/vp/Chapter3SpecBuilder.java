package com.patrolline.vp;

import com.vp.plugin.DiagramManager;
import com.vp.plugin.diagram.IClassDiagramUIModel;
import com.vp.plugin.diagram.IComponentDiagramUIModel;
import com.vp.plugin.diagram.IConnectorUIModel;
import com.vp.plugin.diagram.IDiagramElement;
import com.vp.plugin.diagram.IDiagramUIModel;
import com.vp.plugin.diagram.IInteractionDiagramUIModel;
import com.vp.plugin.diagram.IStateDiagramUIModel;
import com.vp.plugin.diagram.IUseCaseDiagramUIModel;
import com.vp.plugin.diagram.connector.IMessageUIModel;
import com.vp.plugin.diagram.shape.IClassUIModel;
import com.vp.plugin.diagram.shape.IInteractionLifeLineUIModel;
import com.vp.plugin.diagram.shape.IUseCaseUIModel;
import com.vp.plugin.model.IActionTypeCall;
import com.vp.plugin.model.IActionTypeReturn;
import com.vp.plugin.model.IActivation;
import com.vp.plugin.model.IActor;
import com.vp.plugin.model.IAssociation;
import com.vp.plugin.model.IClass;
import com.vp.plugin.model.IComponent;
import com.vp.plugin.model.IExtend;
import com.vp.plugin.model.IFinalState2;
import com.vp.plugin.model.IGeneralization;
import com.vp.plugin.model.IInclude;
import com.vp.plugin.model.IInteractionActor;
import com.vp.plugin.model.IInteractionLifeLine;
import com.vp.plugin.model.IMessage;
import com.vp.plugin.model.IModelElement;
import com.vp.plugin.model.IPackage;
import com.vp.plugin.model.IState2;
import com.vp.plugin.model.ISystem;
import com.vp.plugin.model.ITransition2;
import com.vp.plugin.model.IUseCase;
import com.vp.plugin.model.factory.IModelElementFactory;

import java.awt.Point;
import java.io.File;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/**
 * Builds ALL 37 Chapter 3 UML & Architecture diagrams in Visual Paradigm 18
 * from a JSON specification file, preserving VP default colors/styles and
 * accurate UML stereotypes & relationships.
 */
public final class Chapter3SpecBuilder {

    private Chapter3SpecBuilder() {}

    @SuppressWarnings("unchecked")
    public static List<IDiagramUIModel> buildFromJson(DiagramManager dm, IModelElementFactory f, File jsonFile) throws Exception {
        String content = new String(Files.readAllBytes(jsonFile.toPath()), StandardCharsets.UTF_8);
        List<Object> arr = (List<Object>) new MiniJson(content).parse();
        List<IDiagramUIModel> out = new ArrayList<>();
        for (Object item : arr) {
            Map<String, Object> spec = (Map<String, Object>) item;
            String type = str(spec, "type");
            String name = str(spec, "name");
            System.out.println("[PatrolLineVP] Building " + type + ": " + name);
            if ("usecase".equals(type)) {
                out.add(buildUseCase(dm, f, spec));
            } else if ("class".equals(type)) {
                out.add(buildClassDiagram(dm, f, spec));
            } else if ("state".equals(type)) {
                out.add(buildStateDiagram(dm, f, spec));
            } else if ("sequence".equals(type)) {
                out.add(buildSequenceDiagram(dm, f, spec));
            } else if ("component".equals(type)) {
                out.add(buildComponentDiagram(dm, f, spec));
            } else {
                throw new IllegalArgumentException("Unknown diagram type: " + type);
            }
        }
        return out;
    }

    // =========================================================================
    // 1) USE CASE DIAGRAM
    // =========================================================================
    @SuppressWarnings("unchecked")
    private static IUseCaseDiagramUIModel buildUseCase(DiagramManager dm, IModelElementFactory f, Map<String, Object> spec) {
        IUseCaseDiagramUIModel d = (IUseCaseDiagramUIModel) dm.createDiagram(DiagramManager.DIAGRAM_TYPE_USE_CASE_DIAGRAM);
        String diagName = str(spec, "name");
        d.setName(diagName);
        VpStyleUtil.configureDiagramDefaults(d, false);
        d.setShowStereotypes(true);
        d.setShowUseCaseExtensionPoint(false);
        d.setShowExtendCondition(false);

        IPackage pkg = VpStyleUtil.makePackage(f, diagName);
        Map<String, IModelElement> models = new LinkedHashMap<>();
        Map<String, IDiagramElement> uis = new LinkedHashMap<>();

        Map<String, Object> sysSpec = (Map<String, Object>) spec.get("system");
        ISystem sys = f.createSystem();
        sys.setName(str(sysSpec, "name"));
        pkg.addChild(sys);
        IDiagramElement sysUI = VpStyleUtil.place(dm, d, sys,
                num(sysSpec, "x"), num(sysSpec, "y"), num(sysSpec, "w"), num(sysSpec, "h"), null);

        for (Object ao : list(spec, "actors")) {
            Map<String, Object> a = (Map<String, Object>) ao;
            IActor actor = f.createActor();
            actor.setName(str(a, "name"));
            pkg.addChild(actor);
            IDiagramElement ui = VpStyleUtil.place(dm, d, actor,
                    num(a, "x"), num(a, "y"), num(a, "w"), num(a, "h"), null);
            models.put(str(a, "id"), actor);
            uis.put(str(a, "id"), ui);
        }

        for (Object uo : list(spec, "usecases")) {
            Map<String, Object> u = (Map<String, Object>) uo;
            IUseCase uc = sys.createUseCase();
            uc.setName(str(u, "name"));
            IDiagramElement ui = VpStyleUtil.placeChild(dm, d, sysUI, uc,
                    num(u, "x"), num(u, "y"), num(u, "w"), num(u, "h"), null);
            if (ui instanceof IUseCaseUIModel) {
                ((IUseCaseUIModel) ui).setShowExtensionPoint(false);
            }
            models.put(str(u, "id"), uc);
            uis.put(str(u, "id"), ui);
        }

        for (Object ro : list(spec, "rels")) {
            Map<String, Object> r = (Map<String, Object>) ro;
            String kind = str(r, "kind");
            String fromId = str(r, "from");
            String toId = str(r, "to");
            IModelElement fm = models.get(fromId);
            IModelElement tm = models.get(toId);
            IDiagramElement fui = uis.get(fromId);
            IDiagramElement tui = uis.get(toId);
            Point[] pts = parseWaypoints(r, fui, tui);
            if ("generalization".equals(kind)) {
                // In VP OpenAPI, IGeneralization draws the hollow triangle on `from` (superclass/parent).
                // Our JSON spec uses from=child, to=parent, so map from=tm (parent), to=fm (child).
                IGeneralization g = f.createGeneralization();
                g.setFrom(tm);
                g.setTo(fm);
                VpStyleUtil.styleConnector(dm.createConnector(d, g, tui, fui, null), false);
            } else if ("include".equals(kind)) {
                // IInclude draws dashed arrow + <<include>> pointing to `to` (included UC).
                IInclude inc = f.createInclude();
                inc.setFrom(fm);
                inc.setTo(tm);
                VpStyleUtil.styleConnector(dm.createConnector(d, inc, fui, tui, pts), true);
            } else if ("extend".equals(kind)) {
                // In VP OpenAPI, IExtend draws dashed arrow + <<extend>> pointing to `from` (base UC).
                // Our JSON spec uses from=extending, to=base, so map from=tm (base), to=fm (extending).
                IExtend ext = f.createExtend();
                ext.setFrom(tm);
                ext.setTo(fm);
                VpStyleUtil.styleConnector(dm.createConnector(d, ext, tui, fui, null), true);
            } else {
                IAssociation assoc = f.createAssociation();
                assoc.setFrom(fm);
                assoc.setTo(tm);
                VpStyleUtil.styleConnector(dm.createConnector(d, assoc, fui, tui, pts), false);
            }
        }
        return d;
    }

    // =========================================================================
    // 2) CLASS DIAGRAM (Analysis Entity, Analysis Module, Design Entity, Design Module)
    // =========================================================================
    @SuppressWarnings("unchecked")
    private static IClassDiagramUIModel buildClassDiagram(DiagramManager dm, IModelElementFactory f, Map<String, Object> spec) {
        IClassDiagramUIModel d = (IClassDiagramUIModel) dm.createDiagram(DiagramManager.DIAGRAM_TYPE_CLASS_DIAGRAM);
        String diagName = str(spec, "name");
        d.setName(diagName);
        VpStyleUtil.configureDiagramDefaults(d, true);
        d.setShowStereotypes(true);
        boolean showTypes = bool(spec, "showTypes", true);

        IPackage pkg = VpStyleUtil.makePackage(f, diagName);
        Map<String, IClass> models = new LinkedHashMap<>();
        Map<String, IDiagramElement> uis = new LinkedHashMap<>();

        for (Object co : list(spec, "classes")) {
            Map<String, Object> c = (Map<String, Object>) co;
            String id = str(c, "id");
            String name = str(c, "name");
            String stereo = str(c, "stereotype");
            IClass cls = VpStyleUtil.makeClass(pkg, f, name, stereo);
            for (Object ao : list(c, "attrs")) {
                VpStyleUtil.addAttr(cls, String.valueOf(ao));
            }
            for (Object oo : list(c, "ops")) {
                VpStyleUtil.addOp(cls, String.valueOf(oo));
            }
            IDiagramElement ui = VpStyleUtil.place(dm, d, cls,
                    num(c, "x"), num(c, "y"), num(c, "w"), num(c, "h"), null);
            if (ui instanceof IClassUIModel) {
                IClassUIModel cui = (IClassUIModel) ui;
                // Keep classic 3-compartment UML Class rectangle with <<boundary>>/<<control>>/<<entity>> text
                cui.setDisplayAsRobustnessAnalysisIcon(false);
                cui.setDisplayStereotypeIcon(false);
                cui.setOverrideAppearanceWithStereotypeIcon(false);
                if (showTypes) {
                    cui.setShowAttributeType(IClassUIModel.ATTR_SHOW_TYPE_ALL);
                    cui.setShowOperationType(IClassUIModel.ATTR_SHOW_TYPE_ALL);
                }
            }
            models.put(id, cls);
            uis.put(id, ui);
        }

        for (Object ro : list(spec, "rels")) {
            Map<String, Object> r = (Map<String, Object>) ro;
            String kind = str(r, "kind");
            String fromId = str(r, "from");
            String toId = str(r, "to");
            String label = str(r, "label");
            String fromMult = str(r, "fromMult");
            String toMult = str(r, "toMult");
            IClass fm = models.get(fromId);
            IClass tm = models.get(toId);
            IDiagramElement fui = uis.get(fromId);
            IDiagramElement tui = uis.get(toId);
            if (fm == null || tm == null) {
                throw new IllegalStateException("Missing class in " + diagName + ": " + fromId + " -> " + toId);
            }
            Point[] pts = parseWaypoints(r, fui, tui);
            if ("composition".equals(kind)) {
                VpStyleUtil.connectComposition(dm, d, f, fm, fui, tm, tui, label, fromMult, toMult, pts);
            } else if ("aggregation".equals(kind)) {
                VpStyleUtil.connectAggregation(dm, d, f, fm, fui, tm, tui, label, fromMult, toMult, pts);
            } else if ("directed_assoc".equals(kind)) {
                VpStyleUtil.connectDirectedAssoc(dm, d, f, fm, fui, tm, tui, label, fromMult, toMult, pts);
            } else if ("generalization".equals(kind)) {
                // VP OpenAPI puts the generalization hollow triangle on `from` (superclass).
                VpStyleUtil.connectGeneralization(dm, d, f, tm, tui, fm, fui, pts);
            } else if ("realization".equals(kind)) {
                VpStyleUtil.connectRealization(dm, d, f, fm, fui, tm, tui, pts);
            } else if ("dependency".equals(kind)) {
                VpStyleUtil.connectDependency(dm, d, f, fm, fui, tm, tui, label, pts);
            } else {
                VpStyleUtil.connectAssoc(dm, d, f, fm, fui, tm, tui, label, fromMult, toMult, pts);
            }
        }
        return d;
    }

    // =========================================================================
    // 3) STATE MACHINE DIAGRAM
    // =========================================================================
    @SuppressWarnings("unchecked")
    private static IStateDiagramUIModel buildStateDiagram(DiagramManager dm, IModelElementFactory f, Map<String, Object> spec) {
        IStateDiagramUIModel d = (IStateDiagramUIModel) dm.createDiagram(DiagramManager.DIAGRAM_TYPE_STATE_DIAGRAM);
        String diagName = str(spec, "name");
        d.setName(diagName);
        VpStyleUtil.configureDiagramDefaults(d, true);

        Map<String, IModelElement> models = new LinkedHashMap<>();
        Map<String, IDiagramElement> uis = new LinkedHashMap<>();

        for (Object no : list(spec, "nodes")) {
            Map<String, Object> n = (Map<String, Object>) no;
            String id = str(n, "id");
            String kind = str(n, "kind");
            String name = str(n, "name");
            IModelElement m;
            if ("initial".equals(kind)) {
                m = f.createInitialPseudoState();
            } else if ("final".equals(kind)) {
                IFinalState2 fs = f.createFinalState2();
                if (!name.isEmpty()) fs.setName(name);
                m = fs;
            } else {
                IState2 st = f.createState2();
                st.setName(name);
                m = st;
            }
            IDiagramElement ui = VpStyleUtil.place(dm, d, m,
                    num(n, "x"), num(n, "y"), num(n, "w"), num(n, "h"), null);
            models.put(id, m);
            uis.put(id, ui);
        }

        for (Object to : list(spec, "transitions")) {
            Map<String, Object> t = (Map<String, Object>) to;
            String fromId = str(t, "from");
            String toId = str(t, "to");
            String label = str(t, "label");
            IModelElement fm = models.get(fromId);
            IModelElement tm = models.get(toId);
            IDiagramElement fui = uis.get(fromId);
            IDiagramElement tui = uis.get(toId);
            ITransition2 tr = f.createTransition2();
            boolean hasName = !label.isEmpty();
            if (hasName) tr.setName(label);
            tr.setFrom(fm);
            tr.setTo(tm);
            Point[] pts;
            if (fromId.equals(toId)) {
                // Crisp self-loop perched strictly above the state box so label never overlaps state title
                int cx = fui.getX() + fui.getWidth() / 2;
                int topY = fui.getY();
                pts = new Point[]{
                        new Point(cx - 32, topY),
                        new Point(cx - 32, topY - 40),
                        new Point(cx + 32, topY - 40),
                        new Point(cx + 32, topY)
                };
            } else {
                pts = parseWaypoints(t, fui, tui);
            }
            VpStyleUtil.styleConnector(dm.createConnector(d, tr, fui, tui, pts), hasName);
        }
        return d;
    }

    // =========================================================================
    // 4) SEQUENCE DIAGRAM (with Native UML Actor + <<boundary>>/<<control>>/<<entity>>)
    // =========================================================================
    @SuppressWarnings("unchecked")
    private static IInteractionDiagramUIModel buildSequenceDiagram(DiagramManager dm, IModelElementFactory f, Map<String, Object> spec) {
        IInteractionDiagramUIModel d = (IInteractionDiagramUIModel) dm.createDiagram(DiagramManager.DIAGRAM_TYPE_INTERACTION_DIAGRAM);
        String diagName = str(spec, "name");
        d.setName(diagName);
        VpStyleUtil.configureDiagramDefaults(d, false);
        d.setShowStereotypes(true);
        d.setShowSequenceNumbers(false);
        d.setShowActivations(true);
        d.setAutoExtendActivations(true);
        d.setShowMessageName(true);

        List<Object> llSpecs = list(spec, "lifelines");
        List<Object> msgSpecs = list(spec, "messages");

        int stepY = 44;
        int selfExtra = 28;
        int totalH = 140;
        for (Object mo : msgSpecs) {
            Map<String, Object> m = (Map<String, Object>) mo;
            totalH += stepY + ("self".equals(str(m, "kind")) ? selfExtra : 0);
        }
        int llH = Math.max(520, totalH + 65);
        int colStep = llSpecs.size() <= 7 ? 235 : (llSpecs.size() <= 8 ? 220 : 206);
        int llW = llSpecs.size() <= 7 ? 184 : (llSpecs.size() <= 8 ? 174 : 164);

        Map<String, IModelElement> models = new LinkedHashMap<>();
        Map<String, IDiagramElement> uis = new LinkedHashMap<>();
        Map<String, Integer> cxs = new LinkedHashMap<>();
        Map<String, String> kinds = new LinkedHashMap<>();

        int x = 35;
        for (Object lo : llSpecs) {
            Map<String, Object> l = (Map<String, Object>) lo;
            String id = str(l, "id");
            String kind = str(l, "kind");
            String name = str(l, "name");
            kinds.put(id, kind);
            if ("actor".equals(kind)) {
                IInteractionActor actor = f.createInteractionActor();
                actor.setName(name);
                int aw = 70;
                IDiagramElement ui = VpStyleUtil.place(dm, d, actor, x + (llW - aw) / 2, 25, aw, llH, null);
                models.put(id, actor);
                uis.put(id, ui);
                cxs.put(id, x + llW / 2);
            } else {
                IInteractionLifeLine ll = f.createInteractionLifeLine();
                // Display both native VP robustness icon AND explicit <<boundary>>/<<control>>/<<entity>> stereotype label!
                String displayName = kind.isEmpty() ? name : ("«" + kind + "»\n" + name);
                ll.setName(displayName);
                if (!kind.isEmpty()) {
                    ll.addStereotype(kind);
                }
                IDiagramElement ui = VpStyleUtil.place(dm, d, ll, x, 25, llW, llH, null);
                if (ui instanceof IInteractionLifeLineUIModel) {
                    IInteractionLifeLineUIModel lui = (IInteractionLifeLineUIModel) ui;
                    lui.setDisplayStereotypeIcon(true);
                    lui.setShowStereotypeIconName(IInteractionLifeLineUIModel.SHOW_STEREOTYPE_ICON_NAME_YES);
                }
                models.put(id, ll);
                uis.put(id, ui);
                cxs.put(id, x + llW / 2);
            }
            x += colStep;
        }

        // Pre-compute message Y coordinates (matching report sequence diagrams 1-to-1)
        int nMsg = msgSpecs.size();
        int[] msgY = new int[nMsg];
        int curY = 145;
        for (int i = 0; i < nMsg; i++) {
            Map<String, Object> m = (Map<String, Object>) msgSpecs.get(i);
            msgY[i] = curY;
            if ("self".equals(str(m, "kind"))) {
                curY += selfExtra + stepY;
            } else {
                curY += stepY;
            }
        }

        // Compute continuous Activation Bar per participating non-actor lifeline (exact match with report diagrams!)
        Map<String, List<int[]>> actRanges = new LinkedHashMap<>();
        Map<String, Integer> minYMap = new LinkedHashMap<>();
        Map<String, Integer> maxYMap = new LinkedHashMap<>();
        for (String id : models.keySet()) {
            actRanges.put(id, new ArrayList<>());
        }
        for (int i = 0; i < nMsg; i++) {
            Map<String, Object> m = (Map<String, Object>) msgSpecs.get(i);
            String fromId = str(m, "from");
            String toId = str(m, "to");
            String kind = str(m, "kind");
            int y1 = msgY[i];
            int y2 = "self".equals(kind) ? (y1 + selfExtra) : y1;
            if (!"actor".equals(kinds.get(fromId))) {
                minYMap.put(fromId, Math.min(minYMap.getOrDefault(fromId, y1), y1));
                maxYMap.put(fromId, Math.max(maxYMap.getOrDefault(fromId, y2), y2));
            }
            if (!"actor".equals(kinds.get(toId))) {
                minYMap.put(toId, Math.min(minYMap.getOrDefault(toId, y1), y1));
                maxYMap.put(toId, Math.max(maxYMap.getOrDefault(toId, y2), y2));
            }
        }
        for (String id : minYMap.keySet()) {
            int sY = minYMap.get(id) - 8;
            int eY = Math.max(sY + 24, maxYMap.get(id) + 8);
            actRanges.get(id).add(new int[]{sY, eY});
        }

        // Materialize IActivation models + UI shapes on every non-actor lifeline
        Map<String, List<IActivation>> actModels = new LinkedHashMap<>();
        int actW = 10;
        for (Map.Entry<String, List<int[]>> entry : actRanges.entrySet()) {
            String id = entry.getKey();
            List<IActivation> created = new ArrayList<>();
            actModels.put(id, created);
            if ("actor".equals(kinds.get(id))) continue;
            IModelElement mEl = models.get(id);
            IDiagramElement llUI = uis.get(id);
            int cx = cxs.get(id);
            for (int[] seg : entry.getValue()) {
                IActivation act = f.createActivation();
                if (mEl instanceof IInteractionLifeLine) {
                    ((IInteractionLifeLine) mEl).addActivation(act);
                }
                VpStyleUtil.placeChild(dm, d, llUI, act, cx - actW / 2, seg[0], actW, Math.max(24, seg[1] - seg[0]), null);
                created.add(act);
            }
        }

        for (int i = 0; i < nMsg; i++) {
            Map<String, Object> m = (Map<String, Object>) msgSpecs.get(i);
            String fromId = str(m, "from");
            String toId = str(m, "to");
            String rawLabel = str(m, "label");
            // Prefix exact sequence number "1: ", "2: ", ... unless already numbered (e.g. Hinh 3.24)
            String label = rawLabel.matches("^\\d+[a-z]?:?\\..*") || rawLabel.matches("^\\d+:.*")
                    ? rawLabel
                    : ((i + 1) + ": " + rawLabel);
            String kind = str(m, "kind");
            int y = msgY[i];
            IModelElement fm = models.get(fromId);
            IModelElement tm = models.get(toId);
            IDiagramElement fui = uis.get(fromId);
            IDiagramElement tui = uis.get(toId);
            int x1 = cxs.get(fromId);
            int x2 = cxs.get(toId);

            IMessage msg = f.createMessage();
            msg.setName(label);
            msg.setFrom(fm);
            msg.setTo(tm);
            IActivation fromAct = findActivationAt(actRanges.get(fromId), actModels.get(fromId), y);
            IActivation toAct = findActivationAt(actRanges.get(toId), actModels.get(toId), y);
            if (fromAct != null) msg.setFromActivation(fromAct);
            if (toAct != null) msg.setToActivation(toAct);

            Point[] pts;
            if ("self".equals(kind)) {
                msg.setType(IMessage.TYPE_SELF_MESSAGE);
                IActionTypeCall act = f.createActionTypeCall();
                msg.setActionType(act);
                int rx = x1 + actW / 2;
                pts = new Point[]{
                        new Point(rx, y),
                        new Point(rx + 46, y),
                        new Point(rx + 46, y + selfExtra),
                        new Point(rx, y + selfExtra)
                };
            } else if ("return".equals(kind)) {
                msg.setType(IMessage.TYPE_MESSAGE);
                IActionTypeReturn ret = f.createActionTypeReturn();
                msg.setActionType(ret);
                int dir = x2 >= x1 ? 1 : -1;
                pts = new Point[]{new Point(x1 + dir * (actW / 2), y), new Point(x2 - dir * (actW / 2), y)};
            } else {
                msg.setType(IMessage.TYPE_MESSAGE);
                IActionTypeCall act = f.createActionTypeCall();
                msg.setActionType(act);
                int dir = x2 >= x1 ? 1 : -1;
                pts = new Point[]{new Point(x1 + dir * (actW / 2), y), new Point(x2 - dir * (actW / 2), y)};
            }
            IConnectorUIModel c = VpStyleUtil.styleConnector(dm.createConnector(d, msg, fui, tui, pts), true);
            if (c instanceof IMessageUIModel) {
                IMessageUIModel mui = (IMessageUIModel) c;
                mui.setShowMessageName(IMessageUIModel.SHOW_MESSAGE_NAME_YES);
                mui.setShowMessageOperationSignature(IMessageUIModel.SHOW_MSG_OPERATION_SIGNATURE_HIDE);
                mui.setRequestResetCaption(true);
                mui.setRequestResetCaptionSize(true);
            }
        }
        return d;
    }

    private static IActivation findActivationAt(List<int[]> ranges, List<IActivation> acts, int y) {
        if (ranges == null || acts == null) return null;
        for (int i = 0; i < ranges.size() && i < acts.size(); i++) {
            int[] seg = ranges.get(i);
            if (y >= seg[0] - 2 && y <= seg[1] + 2) {
                return acts.get(i);
            }
        }
        return null;
    }

    // =========================================================================
    // 5) COMPONENT DIAGRAM (5-Layer Arch & AI Architecture)
    // =========================================================================
    @SuppressWarnings("unchecked")
    private static IComponentDiagramUIModel buildComponentDiagram(DiagramManager dm, IModelElementFactory f, Map<String, Object> spec) {
        IComponentDiagramUIModel d = (IComponentDiagramUIModel) dm.createDiagram(DiagramManager.DIAGRAM_TYPE_COMPONENT_DIAGRAM);
        String diagName = str(spec, "name");
        d.setName(diagName);
        VpStyleUtil.configureDiagramDefaults(d, true);

        IPackage rootPkg = VpStyleUtil.makePackage(f, diagName);
        Map<String, IComponent> comps = new LinkedHashMap<>();
        Map<String, IDiagramElement> uis = new LinkedHashMap<>();

        for (Object po : list(spec, "packages")) {
            Map<String, Object> p = (Map<String, Object>) po;
            IPackage pkg = VpStyleUtil.makePackage(f, str(p, "name"));
            rootPkg.addChild(pkg);
            IDiagramElement pkgUI = VpStyleUtil.place(dm, d, pkg,
                    num(p, "x"), num(p, "y"), num(p, "w"), num(p, "h"), null);
            for (Object co : list(p, "comps")) {
                Map<String, Object> c = (Map<String, Object>) co;
                IComponent comp = f.createComponent();
                comp.setName(str(c, "name"));
                pkg.addChild(comp);
                IDiagramElement cui = VpStyleUtil.placeChild(dm, d, pkgUI, comp,
                        num(c, "x"), num(c, "y"), num(c, "w"), num(c, "h"), null);
                comps.put(str(c, "id"), comp);
                uis.put(str(c, "id"), cui);
            }
        }

        for (Object depO : list(spec, "deps")) {
            Map<String, Object> dep = (Map<String, Object>) depO;
            String fromId = str(dep, "from");
            String toId = str(dep, "to");
            String label = str(dep, "label");
            VpStyleUtil.connectDependency(dm, d, f,
                    comps.get(fromId), uis.get(fromId),
                    comps.get(toId), uis.get(toId),
                    label, null);
        }
        return d;
    }

    // =========================================================================
    // Helpers
    // =========================================================================
    @SuppressWarnings("unchecked")
    private static Point[] parseWaypoints(Map<String, Object> relObj, IDiagramElement fromUI, IDiagramElement toUI) {
        List<Object> raw = list(relObj, "pts");
        if (raw.isEmpty()) return null;
        Point[] mids = new Point[raw.size()];
        for (int i = 0; i < raw.size(); i++) {
            List<Object> pair = (List<Object>) raw.get(i);
            mids[i] = new Point(((Number) pair.get(0)).intValue(), ((Number) pair.get(1)).intValue());
        }
        Point[] pts = new Point[mids.length + 2];
        pts[0] = edgeAnchor(fromUI, mids[0]);
        System.arraycopy(mids, 0, pts, 1, mids.length);
        pts[pts.length - 1] = edgeAnchor(toUI, mids[mids.length - 1]);
        return pts;
    }

    /** Snaps connector endpoint strictly onto the outer border of `box` facing `toward` (never inside the box!). */
    private static Point edgeAnchor(IDiagramElement box, Point toward) {
        int x = box.getX();
        int y = box.getY();
        int w = box.getWidth();
        int h = box.getHeight();
        int cx = x + w / 2;
        int cy = y + h / 2;
        int padX = Math.min(18, Math.max(2, w / 6));
        int padY = Math.min(18, Math.max(2, h / 6));
        int clampedX = Math.max(x + padX, Math.min(x + w - padX, toward.x));
        int clampedY = Math.max(y + padY, Math.min(y + h - padY, toward.y));
        if (toward.y < y) {
            return new Point(clampedX, y);
        } else if (toward.y > y + h) {
            return new Point(clampedX, y + h);
        } else if (toward.x < x) {
            return new Point(x, clampedY);
        } else if (toward.x > x + w) {
            return new Point(x + w, clampedY);
        }
        // Fallback if midpoint is inside box
        return new Point(cx, cy);
    }

    private static String str(Map<String, Object> m, String key) {
        Object v = m.get(key);
        return v == null ? "" : String.valueOf(v);
    }

    private static int num(Map<String, Object> m, String key) {
        Object v = m.get(key);
        return v instanceof Number ? ((Number) v).intValue() : 0;
    }

    private static boolean bool(Map<String, Object> m, String key, boolean def) {
        Object v = m.get(key);
        return v instanceof Boolean ? (Boolean) v : def;
    }

    @SuppressWarnings("unchecked")
    private static List<Object> list(Map<String, Object> m, String key) {
        Object v = m.get(key);
        return v instanceof List ? (List<Object>) v : new ArrayList<>();
    }

    // =========================================================================
    // Minimal Zero-Dependency JSON Parser (RFC 8259 compliant, UTF-8 safe)
    // =========================================================================
    private static final class MiniJson {
        private final String s;
        private int p = 0;

        MiniJson(String s) {
            this.s = s;
        }

        Object parse() {
            skipWs();
            return readValue();
        }

        private void skipWs() {
            while (p < s.length()) {
                char c = s.charAt(p);
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n') p++;
                else break;
            }
        }

        private Object readValue() {
            skipWs();
            char c = s.charAt(p);
            if (c == '{') return readObject();
            if (c == '[') return readArray();
            if (c == '"') return readString();
            if (c == 't') { p += 4; return Boolean.TRUE; }
            if (c == 'f') { p += 5; return Boolean.FALSE; }
            if (c == 'n') { p += 4; return null; }
            return readNumber();
        }

        private Map<String, Object> readObject() {
            Map<String, Object> map = new LinkedHashMap<>();
            p++; // '{'
            skipWs();
            if (p < s.length() && s.charAt(p) == '}') { p++; return map; }
            while (p < s.length()) {
                skipWs();
                String key = readString();
                skipWs();
                p++; // ':'
                Object val = readValue();
                map.put(key, val);
                skipWs();
                if (s.charAt(p) == ',') { p++; }
                else { p++; break; } // '}'
            }
            return map;
        }

        private List<Object> readArray() {
            List<Object> arr = new ArrayList<>();
            p++; // '['
            skipWs();
            if (p < s.length() && s.charAt(p) == ']') { p++; return arr; }
            while (p < s.length()) {
                arr.add(readValue());
                skipWs();
                if (s.charAt(p) == ',') { p++; }
                else { p++; break; } // ']'
            }
            return arr;
        }

        private String readString() {
            p++; // '"'
            StringBuilder sb = new StringBuilder();
            while (p < s.length()) {
                char c = s.charAt(p++);
                if (c == '"') break;
                if (c == '\\') {
                    char e = s.charAt(p++);
                    switch (e) {
                        case '"': sb.append('"'); break;
                        case '\\': sb.append('\\'); break;
                        case '/': sb.append('/'); break;
                        case 'b': sb.append('\b'); break;
                        case 'f': sb.append('\f'); break;
                        case 'n': sb.append('\n'); break;
                        case 'r': sb.append('\r'); break;
                        case 't': sb.append('\t'); break;
                        case 'u':
                            String hex = s.substring(p, p + 4);
                            sb.append((char) Integer.parseInt(hex, 16));
                            p += 4;
                            break;
                        default: sb.append(e);
                    }
                } else {
                    sb.append(c);
                }
            }
            return sb.toString();
        }

        private Number readNumber() {
            int start = p;
            boolean isFloat = false;
            while (p < s.length()) {
                char c = s.charAt(p);
                if (c == '-' || c == '+' || (c >= '0' && c <= '9')) p++;
                else if (c == '.' || c == 'e' || c == 'E') { isFloat = true; p++; }
                else break;
            }
            String numStr = s.substring(start, p);
            return isFloat ? Double.parseDouble(numStr) : Long.parseLong(numStr);
        }
    }
}
