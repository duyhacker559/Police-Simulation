package com.patrolline.vp;

import com.vp.plugin.DiagramManager;
import com.vp.plugin.diagram.IConnectorUIModel;
import com.vp.plugin.diagram.IDiagramElement;
import com.vp.plugin.diagram.IDiagramUIModel;
import com.vp.plugin.diagram.IShapeUIModel;
import com.vp.plugin.diagram.shape.IClassUIModel;
import com.vp.plugin.model.IAssociation;
import com.vp.plugin.model.IAssociationEnd;
import com.vp.plugin.model.IAttribute;
import com.vp.plugin.model.IClass;
import com.vp.plugin.model.IDependency;
import com.vp.plugin.model.IGeneralization;
import com.vp.plugin.model.IModelElement;
import com.vp.plugin.model.IOperation;
import com.vp.plugin.model.IPackage;
import com.vp.plugin.model.IParameter;
import com.vp.plugin.model.IRealization;
import com.vp.plugin.model.factory.IModelElementFactory;

import java.awt.Color;
import java.awt.Point;

public final class VpStyleUtil {

    public static final Color FILL_WHITE = new Color(255, 255, 255);
    public static final Color FILL_LIGHT_GRAY = new Color(245, 247, 250);
    public static final Color FILL_HEADER_GRAY = new Color(232, 236, 242);
    public static final Color FILL_SOFT_BLUE = new Color(235, 243, 252);
    public static final Color FILL_SOFT_AMBER = new Color(252, 246, 234);
    public static final Color FILL_SOFT_GREEN = new Color(238, 248, 241);

    private VpStyleUtil() {}

    public static void configureDiagramDefaults(IDiagramUIModel d, boolean rectilinear) {
        d.setAlignToGrid(false);
        d.setShowStereotypes(true);
        d.setShowConnectorName(IDiagramUIModel.SHOW_CONNECTOR_NAME_YES);
        d.setPaintConnectorThroughLabel(IDiagramUIModel.PAINT_CONNECTOR_THROUGH_LABEL_NO);
        d.setConnectorLabelOrientation(IConnectorUIModel.CLO_HORIZONTAL_ONLY);
        if (rectilinear) {
            d.setConnectorStyle(IConnectorUIModel.CS_RECTI_LINEAR);
        }
    }

    public static IDiagramElement place(DiagramManager dm, IDiagramUIModel diagram, IModelElement model,
                                        int x, int y, int w, int h, Color fill) {
        IDiagramElement el = dm.createDiagramElement(diagram, model);
        el.setBounds(x, y, w, h);
        el.setRequestResetCaption(true);
        el.setRequestResetCaptionSize(true);
        return el;
    }

    public static IDiagramElement placeChild(DiagramManager dm, IDiagramUIModel diagram, IDiagramElement parentUI,
                                             IModelElement model, int x, int y, int w, int h, Color fill) {
        IDiagramElement el = dm.createDiagramElement(diagram, model);
        if (parentUI != null && el instanceof IShapeUIModel) {
            parentUI.addChild((IShapeUIModel) el);
        }
        el.setBounds(x, y, w, h);
        el.setRequestResetCaption(true);
        el.setRequestResetCaptionSize(true);
        return el;
    }

    public static void setSolidFill(IShapeUIModel shape, Color color) {
        // Intentionally left empty to preserve Visual Paradigm default fill colors.
    }

    public static IPackage makePackage(IModelElementFactory f, String name) {
        IPackage pkg = f.createPackage();
        pkg.setName(name);
        return pkg;
    }

    public static IClass makeClass(IModelElement parent, IModelElementFactory f, String name, String stereotype) {
        IClass cls = f.createClass();
        cls.setName(name);
        if (stereotype != null && !stereotype.isEmpty()) {
            cls.addStereotype(stereotype);
        }
        if (parent != null) {
            parent.addChild(cls);
        }
        return cls;
    }

    /** Adds attribute cleanly parsing optional leading "+", "-", "#" and ": type" */
    public static void addAttr(IClass cls, String rawSpec) {
        String s = rawSpec.trim();
        String vis = IClass.VISIBILITY_PUBLIC;
        if (s.startsWith("+")) {
            vis = IClass.VISIBILITY_PUBLIC;
            s = s.substring(1).trim();
        } else if (s.startsWith("-")) {
            vis = IClass.VISIBILITY_PRIVATE;
            s = s.substring(1).trim();
        } else if (s.startsWith("#")) {
            vis = IClass.VISIBILITY_PROTECTED;
            s = s.substring(1).trim();
        }
        String name = s;
        String type = null;
        int colon = s.indexOf(':');
        if (colon > 0) {
            name = s.substring(0, colon).trim();
            type = s.substring(colon + 1).trim();
        }
        IAttribute attr = cls.createAttribute();
        attr.setVisibility(vis);
        attr.setName(name);
        if (type != null && !type.isEmpty()) {
            attr.setType(type);
        }
    }

    /** Adds operation cleanly with optional return type after "): " without double () */
    public static void addOp(IClass cls, String rawSpec) {
        String s = rawSpec.trim();
        String vis = IClass.VISIBILITY_PUBLIC;
        if (s.startsWith("-")) {
            vis = IClass.VISIBILITY_PRIVATE;
            s = s.substring(1).trim();
        } else if (s.startsWith("+")) {
            s = s.substring(1).trim();
        }
        String opName = s;
        String retType = null;
        int idx = s.lastIndexOf("):");
        if (idx > 0) {
            opName = s.substring(0, idx + 1).trim();
            retType = s.substring(idx + 2).trim();
        }
        int paren = opName.indexOf('(');
        String argsInside = "";
        if (paren > 0 && opName.endsWith(")")) {
            argsInside = opName.substring(paren + 1, opName.length() - 1).trim();
            opName = opName.substring(0, paren).trim();
        }
        IOperation op = cls.createOperation();
        op.setVisibility(vis);
        op.setName(opName);
        if (!argsInside.isEmpty()) {
            IParameter p = op.createParameter();
            p.setName(argsInside);
        }
        if (retType != null && !retType.isEmpty()) {
            op.setReturnType(retType);
        }
    }

    public static void styleClassUI(IDiagramElement el) {
        if (el instanceof IClassUIModel) {
            IClassUIModel cui = (IClassUIModel) el;
            cui.setShowAttributeType(IClassUIModel.ATTR_SHOW_TYPE_ALL);
            cui.setShowOperationType(IClassUIModel.ATTR_SHOW_TYPE_ALL);
        }
    }

    public static IConnectorUIModel styleConnector(IDiagramElement el, boolean showName) {
        if (el instanceof IConnectorUIModel) {
            IConnectorUIModel c = (IConnectorUIModel) el;
            c.setShowConnectorName(showName ? IDiagramUIModel.SHOW_CONNECTOR_NAME_YES : IDiagramUIModel.SHOW_CONNECTOR_NAME_NO);
            c.setPaintThroughLabel(IDiagramUIModel.PAINT_CONNECTOR_THROUGH_LABEL_NO);
            c.setConnectorLabelOrientation(IConnectorUIModel.CLO_HORIZONTAL_ONLY);
            c.setRequestResetCaption(true);
            c.setRequestResetCaptionSize(true);
            return c;
        }
        return null;
    }

    /** Builds a full waypoint path from center of fromUI -> midpoints -> center of toUI */
    public static Point[] pathThrough(IDiagramElement fromUI, IDiagramElement toUI, Point... mids) {
        Point[] pts = new Point[mids.length + 2];
        pts[0] = center(fromUI);
        System.arraycopy(mids, 0, pts, 1, mids.length);
        pts[pts.length - 1] = center(toUI);
        return pts;
    }

    public static Point center(IDiagramElement el) {
        return new Point(el.getX() + el.getWidth() / 2, el.getY() + el.getHeight() / 2);
    }

    public static IConnectorUIModel connectAssoc(DiagramManager dm, IDiagramUIModel d, IModelElementFactory f,
                                                 IModelElement fromModel, IDiagramElement fromUI,
                                                 IModelElement toModel, IDiagramElement toUI,
                                                 String label, String fromMult, String toMult, Point[] pts) {
        return connectAssocTyped(dm, d, f, fromModel, fromUI, toModel, toUI, label, fromMult, toMult, null, false, pts);
    }

    public static IConnectorUIModel connectAssocTyped(DiagramManager dm, IDiagramUIModel d, IModelElementFactory f,
                                                      IModelElement fromModel, IDiagramElement fromUI,
                                                      IModelElement toModel, IDiagramElement toUI,
                                                      String label, String fromMult, String toMult,
                                                      String fromAggKind, boolean toNavigable, Point[] pts) {
        IAssociation assoc = f.createAssociation();
        if (label != null && !label.isEmpty()) {
            assoc.setName(label);
        }
        assoc.setFrom(fromModel);
        assoc.setTo(toModel);
        if (assoc.getFromEnd() instanceof IAssociationEnd) {
            IAssociationEnd fe = (IAssociationEnd) assoc.getFromEnd();
            if (fromMult != null && !fromMult.isEmpty()) {
                fe.setMultiplicity(fromMult);
            }
            if (fromAggKind != null && !fromAggKind.isEmpty()) {
                fe.setAggregationKind(fromAggKind);
            }
        }
        if (assoc.getToEnd() instanceof IAssociationEnd) {
            IAssociationEnd te = (IAssociationEnd) assoc.getToEnd();
            if (toMult != null && !toMult.isEmpty()) {
                te.setMultiplicity(toMult);
            }
            if (toNavigable) {
                te.setNavigable(IAssociationEnd.NAVIGABLE_NAVIGABLE);
            }
        }
        IDiagramElement conn = dm.createConnector(d, assoc, fromUI, toUI, pts);
        return styleConnector(conn, label != null && !label.isEmpty());
    }

    public static IConnectorUIModel connectComposition(DiagramManager dm, IDiagramUIModel d, IModelElementFactory f,
                                                       IModelElement wholeModel, IDiagramElement wholeUI,
                                                       IModelElement partModel, IDiagramElement partUI,
                                                       String label, String wholeMult, String partMult, Point[] pts) {
        return connectAssocTyped(dm, d, f, wholeModel, wholeUI, partModel, partUI,
                label, wholeMult, partMult, IAssociationEnd.AGGREGATION_KIND_COMPOSITED, false, pts);
    }

    public static IConnectorUIModel connectAggregation(DiagramManager dm, IDiagramUIModel d, IModelElementFactory f,
                                                       IModelElement wholeModel, IDiagramElement wholeUI,
                                                       IModelElement partModel, IDiagramElement partUI,
                                                       String label, String wholeMult, String partMult, Point[] pts) {
        return connectAssocTyped(dm, d, f, wholeModel, wholeUI, partModel, partUI,
                label, wholeMult, partMult, IAssociationEnd.AGGREGATION_KIND_SHARED, false, pts);
    }

    public static IConnectorUIModel connectDirectedAssoc(DiagramManager dm, IDiagramUIModel d, IModelElementFactory f,
                                                         IModelElement fromModel, IDiagramElement fromUI,
                                                         IModelElement toModel, IDiagramElement toUI,
                                                         String label, String fromMult, String toMult, Point[] pts) {
        return connectAssocTyped(dm, d, f, fromModel, fromUI, toModel, toUI,
                label, fromMult, toMult, null, true, pts);
    }

    public static String convertMermaidGenerics(String s) {
        if (s == null || s.indexOf('~') < 0) return s;
        StringBuilder out = new StringBuilder();
        boolean open = true;
        for (int i = 0; i < s.length(); i++) {
            char ch = s.charAt(i);
            if (ch == '~') {
                out.append(open ? '<' : '>');
                open = !open;
            } else {
                out.append(ch);
            }
        }
        return out.toString();
    }

    /** Parses Mermaid attribute line like "+List~ItemInstance~ Items" or enum literals. */
    public static void addMermaidAttr(IClass cls, String rawSpec, boolean isEnum) {
        String s = convertMermaidGenerics(rawSpec.trim());
        if (s.isEmpty()) return;
        if (isEnum) {
            for (String tok : s.split("\\s+")) {
                String lit = tok.trim();
                if (!lit.isEmpty()) {
                    IAttribute a = cls.createAttribute();
                    a.setVisibility(IClass.VISIBILITY_PUBLIC);
                    a.setName(lit);
                }
            }
            return;
        }
        String vis = IClass.VISIBILITY_PUBLIC;
        if (s.startsWith("+")) {
            vis = IClass.VISIBILITY_PUBLIC;
            s = s.substring(1).trim();
        } else if (s.startsWith("-")) {
            vis = IClass.VISIBILITY_PRIVATE;
            s = s.substring(1).trim();
        } else if (s.startsWith("#")) {
            vis = IClass.VISIBILITY_PROTECTED;
            s = s.substring(1).trim();
        }
        String name = s;
        String type = null;
        int lastSp = s.lastIndexOf(' ');
        if (lastSp > 0) {
            type = s.substring(0, lastSp).trim();
            name = s.substring(lastSp + 1).trim();
        }
        IAttribute attr = cls.createAttribute();
        attr.setVisibility(vis);
        attr.setName(name);
        if (type != null && !type.isEmpty()) {
            attr.setType(type);
        }
    }

    /** Parses Mermaid operation line like "+ExecuteTurnAsync(...) InterrogationTurnResult". */
    public static void addMermaidOp(IClass cls, String rawSpec) {
        String s = convertMermaidGenerics(rawSpec.trim());
        if (s.isEmpty()) return;
        String vis = IClass.VISIBILITY_PUBLIC;
        if (s.startsWith("+")) {
            vis = IClass.VISIBILITY_PUBLIC;
            s = s.substring(1).trim();
        } else if (s.startsWith("-")) {
            vis = IClass.VISIBILITY_PRIVATE;
            s = s.substring(1).trim();
        } else if (s.startsWith("#")) {
            vis = IClass.VISIBILITY_PROTECTED;
            s = s.substring(1).trim();
        }
        int lp = s.indexOf('(');
        int rp = s.lastIndexOf(')');
        String opName = s;
        String argsInside = "";
        String retType = null;
        if (lp > 0 && rp > lp) {
            opName = s.substring(0, lp).trim();
            argsInside = s.substring(lp + 1, rp).trim();
            String tail = s.substring(rp + 1).trim();
            if (tail.startsWith(":")) {
                tail = tail.substring(1).trim();
            }
            if (!tail.isEmpty()) {
                retType = tail;
            }
        }
        IOperation op = cls.createOperation();
        op.setVisibility(vis);
        op.setName(opName);
        if (!argsInside.isEmpty()) {
            for (String rawArg : argsInside.split(",")) {
                String a = rawArg.trim();
                if (!a.isEmpty()) {
                    IParameter p = op.createParameter();
                    p.setName(a);
                }
            }
        }
        if (retType != null && !retType.isEmpty()) {
            op.setReturnType(retType);
        }
    }

    public static IConnectorUIModel connectGeneralization(DiagramManager dm, IDiagramUIModel d, IModelElementFactory f,
                                                          IModelElement child, IDiagramElement childUI,
                                                          IModelElement parent, IDiagramElement parentUI, Point[] pts) {
        IGeneralization gen = f.createGeneralization();
        gen.setFrom(child);
        gen.setTo(parent);
        return styleConnector(dm.createConnector(d, gen, childUI, parentUI, pts), false);
    }

    public static IConnectorUIModel connectRealization(DiagramManager dm, IDiagramUIModel d, IModelElementFactory f,
                                                       IModelElement impl, IDiagramElement implUI,
                                                       IModelElement iface, IDiagramElement ifaceUI, Point[] pts) {
        IRealization real = f.createRealization();
        real.setFrom(impl);
        real.setTo(iface);
        return styleConnector(dm.createConnector(d, real, implUI, ifaceUI, pts), false);
    }

    public static IConnectorUIModel connectDependency(DiagramManager dm, IDiagramUIModel d, IModelElementFactory f,
                                                      IModelElement from, IDiagramElement fromUI,
                                                      IModelElement to, IDiagramElement toUI, String label, Point[] pts) {
        IDependency dep = f.createDependency();
        if (label != null && !label.isEmpty()) {
            dep.setName(label);
        }
        dep.setFrom(from);
        dep.setTo(to);
        return styleConnector(dm.createConnector(d, dep, fromUI, toUI, pts), label != null && !label.isEmpty());
    }
}
