package com.patrolline.vp;

import com.vp.plugin.DiagramManager;
import com.vp.plugin.diagram.IClassDiagramUIModel;
import com.vp.plugin.diagram.IDiagramElement;
import com.vp.plugin.diagram.IShapeUIModel;
import com.vp.plugin.diagram.LayoutOption;
import com.vp.plugin.model.IClass;
import com.vp.plugin.model.IPackage;
import com.vp.plugin.model.factory.IModelElementFactory;

import java.io.File;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.HashMap;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

public final class MermaidClassDiagramBuilder {

    private static final Pattern CLASS_START_BRACE = Pattern.compile("^class\\s+(\\S+)\\s*\\{\\s*$");
    private static final Pattern CLASS_SIMPLE = Pattern.compile("^class\\s+(\\S+)\\s*$");
    private static final Pattern STEREOTYPE = Pattern.compile("^<<(.+)>>$");
    private static final Pattern RELATION = Pattern.compile(
            "^(\\S+)\\s+(?:\"([^\"]*)\"\\s+)?(<\\|--|<\\|\\.\\.|\\.\\.\\|>|\\*--|o--|-->|\\.\\.>)\\s+(?:\"([^\"]*)\"\\s+)?(\\S+)(?:\\s*:\\s*(.+))?$"
    );

    private static final class ClassSpec {
        final String name;
        String stereotype;
        final List<String> attrs = new ArrayList<>();
        final List<String> ops = new ArrayList<>();
        int width;
        int height;

        ClassSpec(String name) {
            this.name = name;
        }
    }

    private static final class RelSpec {
        final String left;
        final String leftMult;
        final String op;
        final String rightMult;
        final String right;
        final String label;

        RelSpec(String left, String leftMult, String op, String rightMult, String right, String label) {
            this.left = left;
            this.leftMult = leftMult;
            this.op = op;
            this.rightMult = rightMult;
            this.right = right;
            this.label = label;
        }
    }

    private MermaidClassDiagramBuilder() {}

    public static IClassDiagramUIModel buildFromFile(DiagramManager dm, IModelElementFactory f,
                                                     File mmdFile, String diagramName,
                                                     Set<String> excludedClasses) throws Exception {
        List<String> lines = Files.readAllLines(mmdFile.toPath(), StandardCharsets.UTF_8);

        Map<String, ClassSpec> classes = new LinkedHashMap<>();
        List<RelSpec> rels = new ArrayList<>();
        ClassSpec current = null;

        for (String raw : lines) {
            String line = raw.trim();
            if (line.isEmpty() || line.startsWith("%%") || line.equals("classDiagram") || line.startsWith("direction ")) {
                continue;
            }
            if (current != null) {
                if (line.equals("}")) {
                    current = null;
                    continue;
                }
                Matcher ms = STEREOTYPE.matcher(line);
                if (ms.matches()) {
                    current.stereotype = ms.group(1).trim();
                } else if (line.contains("(") && line.contains(")")) {
                    current.ops.add(line);
                } else {
                    current.attrs.add(line);
                }
                continue;
            }

            Matcher mb = CLASS_START_BRACE.matcher(line);
            if (mb.matches()) {
                current = classes.computeIfAbsent(mb.group(1).trim(), ClassSpec::new);
                continue;
            }
            Matcher msimp = CLASS_SIMPLE.matcher(line);
            if (msimp.matches()) {
                classes.computeIfAbsent(msimp.group(1).trim(), ClassSpec::new);
                continue;
            }
            Matcher mr = RELATION.matcher(line);
            if (mr.matches()) {
                String left = mr.group(1).trim();
                String leftMult = mr.group(2);
                String op = mr.group(3).trim();
                String rightMult = mr.group(4);
                String right = mr.group(5).trim();
                String label = mr.group(6) != null ? mr.group(6).trim() : null;
                classes.computeIfAbsent(left, ClassSpec::new);
                classes.computeIfAbsent(right, ClassSpec::new);
                rels.add(new RelSpec(left, leftMult, op, rightMult, right, label));
            }
        }

        if (excludedClasses != null && !excludedClasses.isEmpty()) {
            for (String ex : excludedClasses) {
                classes.remove(ex);
            }
            rels.removeIf(r -> excludedClasses.contains(r.left) || excludedClasses.contains(r.right));
        }

        // Build VP model & compute exact generous box sizes
        IClassDiagramUIModel d = (IClassDiagramUIModel) dm.createDiagram(DiagramManager.DIAGRAM_TYPE_CLASS_DIAGRAM);
        d.setName(diagramName);
        VpStyleUtil.configureDiagramDefaults(d, true);

        IPackage pkg = VpStyleUtil.makePackage(f, diagramName);
        Map<String, IClass> modelMap = new LinkedHashMap<>();

        for (ClassSpec spec : classes.values()) {
            IClass cls = VpStyleUtil.makeClass(pkg, f, spec.name, spec.stereotype);
            boolean isEnum = "enumeration".equalsIgnoreCase(spec.stereotype);
            int attrLineCount = 0;
            int maxChars = spec.name.length() + 4;
            if (spec.stereotype != null) {
                maxChars = Math.max(maxChars, spec.stereotype.length() + 6);
            }
            for (String a : spec.attrs) {
                VpStyleUtil.addMermaidAttr(cls, a, isEnum);
                if (isEnum) {
                    String[] toks = a.trim().split("\\s+");
                    attrLineCount += toks.length;
                    for (String tok : toks) {
                        maxChars = Math.max(maxChars, tok.length() + 4);
                    }
                } else {
                    attrLineCount++;
                    // VP displays "+name : Type" (adds 3 chars for " : ")
                    maxChars = Math.max(maxChars, VpStyleUtil.convertMermaidGenerics(a).length() + 4);
                }
            }
            for (String o : spec.ops) {
                VpStyleUtil.addMermaidOp(cls, o);
                maxChars = Math.max(maxChars, VpStyleUtil.convertMermaidGenerics(o).length() + 4);
            }

            int opCount = spec.ops.size();
            spec.width = Math.max(165, Math.min(430, (int) Math.ceil(maxChars * 7.4) + 34));
            spec.height = 36
                    + (spec.stereotype != null ? 18 : 0)
                    + (attrLineCount > 0 ? 10 + attrLineCount * 16 : 0)
                    + (opCount > 0 ? 10 + opCount * 16 : 0)
                    + 12;
            modelMap.put(spec.name, cls);
        }

        // Compute clean topological layers (parent -> child) with cycle handling
        Map<String, List<String>> children = new LinkedHashMap<>();
        Map<String, List<String>> parents = new LinkedHashMap<>();
        for (String name : classes.keySet()) {
            children.put(name, new ArrayList<>());
            parents.put(name, new ArrayList<>());
        }
        for (RelSpec r : rels) {
            String src, dst;
            if ("..|>".equals(r.op)) {
                // left implements right -> put interface (right) above implementor (left)
                src = r.right;
                dst = r.left;
            } else {
                src = r.left;
                dst = r.right;
            }
            if (!src.equals(dst) && children.containsKey(src) && children.containsKey(dst)) {
                children.get(src).add(dst);
                parents.get(dst).add(src);
            }
        }

        Map<String, Integer> layerMap = new HashMap<>();
        for (String name : classes.keySet()) {
            computeLayer(name, parents, layerMap, new HashSet<>());
        }

        // Group into ordered rows; split wide rows to maxPerRow so layout stays balanced
        int maxLayer = 0;
        for (int lv : layerMap.values()) {
            if (lv > maxLayer) maxLayer = lv;
        }
        List<List<String>> rawRows = new ArrayList<>();
        for (int lv = 0; lv <= maxLayer; lv++) {
            List<String> rowList = new ArrayList<>();
            for (String name : classes.keySet()) {
                if (layerMap.getOrDefault(name, 0) == lv) {
                    rowList.add(name);
                }
            }
            if (!rowList.isEmpty()) {
                rawRows.add(rowList);
            }
        }

        // Barycenter ordering to minimize edge crossings
        Map<String, Double> posInRow = new HashMap<>();
        for (int rIdx = 0; rIdx < rawRows.size(); rIdx++) {
            List<String> row = rawRows.get(rIdx);
            if (rIdx > 0) {
                row.sort(Comparator.comparingDouble(n -> {
                    List<String> ps = parents.get(n);
                    double sum = 0;
                    int cnt = 0;
                    for (String p : ps) {
                        Double px = posInRow.get(p);
                        if (px != null) {
                            sum += px;
                            cnt++;
                        }
                    }
                    return cnt > 0 ? sum / cnt : 999.0;
                }));
            }
            for (int k = 0; k < row.size(); k++) {
                posInRow.put(row.get(k), (double) k);
            }
        }

        // Wrap any wide row into sub-rows of at most maxPerRow classes
        int maxPerRow = classes.size() >= 18 ? 5 : 4;
        List<List<String>> rows = new ArrayList<>();
        for (List<String> r : rawRows) {
            if (r.size() <= maxPerRow) {
                rows.add(r);
            } else {
                int chunks = (int) Math.ceil((double) r.size() / maxPerRow);
                int perChunk = (int) Math.ceil((double) r.size() / chunks);
                for (int s = 0; s < r.size(); s += perChunk) {
                    rows.add(new ArrayList<>(r.subList(s, Math.min(r.size(), s + perChunk))));
                }
            }
        }

        // Compute centered non-overlapping (x, y) coordinates with generous corridors
        final int gapX = 90;
        final int gapY = 80;
        final int margin = 50;

        int maxRowWidth = 0;
        int[] rowWidths = new int[rows.size()];
        int[] rowHeights = new int[rows.size()];
        for (int rIdx = 0; rIdx < rows.size(); rIdx++) {
            List<String> row = rows.get(rIdx);
            int rw = 0;
            int rh = 0;
            for (int k = 0; k < row.size(); k++) {
                ClassSpec sp = classes.get(row.get(k));
                rw += sp.width + (k > 0 ? gapX : 0);
                if (sp.height > rh) rh = sp.height;
            }
            rowWidths[rIdx] = rw;
            rowHeights[rIdx] = rh;
            if (rw > maxRowWidth) maxRowWidth = rw;
        }

        Map<String, IDiagramElement> uiMap = new LinkedHashMap<>();
        int curY = margin;
        for (int rIdx = 0; rIdx < rows.size(); rIdx++) {
            List<String> row = rows.get(rIdx);
            int startX = margin + (maxRowWidth - rowWidths[rIdx]) / 2;
            int curX = startX;
            for (String name : row) {
                ClassSpec sp = classes.get(name);
                // Vertically center shorter shapes inside their row
                int y = curY + (rowHeights[rIdx] - sp.height) / 2;
                IDiagramElement el = VpStyleUtil.place(dm, d, modelMap.get(name), curX, y, sp.width, sp.height, VpStyleUtil.FILL_WHITE);
                VpStyleUtil.styleClassUI(el);
                if (el instanceof IShapeUIModel) {
                    ((IShapeUIModel) el).setRequestFitSize(false);
                }
                uiMap.put(name, el);
                curX += sp.width + gapX;
            }
            curY += rowHeights[rIdx] + gapY;
        }

        // Create UML connectors
        for (RelSpec r : rels) {
            IClass lm = modelMap.get(r.left);
            IClass rm = modelMap.get(r.right);
            IDiagramElement lu = uiMap.get(r.left);
            IDiagramElement ru = uiMap.get(r.right);
            if (lm == null || rm == null || lu == null || ru == null) continue;

            switch (r.op) {
                case "<|--":
                    // In VP18 OpenAPI, IGeneralization renders the hollow triangle on the FROM end (superclass)
                    VpStyleUtil.connectGeneralization(dm, d, f, lm, lu, rm, ru, null);
                    break;
                case "<|..":
                    // In VP18 OpenAPI, IRealization renders the hollow triangle on the FROM end (interface)
                    VpStyleUtil.connectRealization(dm, d, f, lm, lu, rm, ru, null);
                    break;
                case "..|>":
                    // right is the interface -> FROM = right, TO = left
                    VpStyleUtil.connectRealization(dm, d, f, rm, ru, lm, lu, null);
                    break;
                case "*--":
                    VpStyleUtil.connectComposition(dm, d, f, lm, lu, rm, ru, r.label, r.leftMult, r.rightMult, null);
                    break;
                case "o--":
                    VpStyleUtil.connectAggregation(dm, d, f, lm, lu, rm, ru, r.label, r.leftMult, r.rightMult, null);
                    break;
                case "-->":
                    VpStyleUtil.connectDirectedAssoc(dm, d, f, lm, lu, rm, ru, r.label, r.leftMult, r.rightMult, null);
                    break;
                case "..>":
                    VpStyleUtil.connectDependency(dm, d, f, lm, lu, rm, ru, r.label, null);
                    break;
                default:
                    VpStyleUtil.connectAssoc(dm, d, f, lm, lu, rm, ru, r.label, r.leftMult, r.rightMult, null);
                    break;
            }
        }

        // Open diagram & route orthogonal connectors cleanly AROUND our fixed non-overlapping boxes!
        try {
            Object router = dm.getClass().getMethod("createOrthogonalEdgeRouterLayoutOption").invoke(dm);
            Class<?> rCls = router.getClass();
            rCls.getMethod("setMinimumDistance", int.class).invoke(router, 18);
            rCls.getMethod("setMinimumDistanceToNode", int.class).invoke(router, 18);
            rCls.getMethod("setLocalCrossingMinimization", boolean.class).invoke(router, true);
            dm.openAndLayoutDiagram(d, (LayoutOption) router);
        } catch (Throwable ex) {
            System.err.println("[MermaidVP] Edge router fallback for " + diagramName + ": " + ex.getMessage());
            dm.openDiagram(d);
        }

        System.out.println("[MermaidVP] Built " + diagramName + " (" + classes.size() + " classes, " + rels.size() + " relations, rows=" + rows.size() + ")");
        return d;
    }

    private static int computeLayer(String node, Map<String, List<String>> parents,
                                    Map<String, Integer> memo, Set<String> stack) {
        Integer cached = memo.get(node);
        if (cached != null) return cached;
        if (!stack.add(node)) return 0; // cycle guard
        int best = 0;
        for (String p : parents.getOrDefault(node, List.of())) {
            int pl = computeLayer(p, parents, memo, stack);
            if (pl + 1 > best) best = pl + 1;
        }
        stack.remove(node);
        // Cap max depth at 5 so long chains stay compact
        best = Math.min(best, 5);
        memo.put(node, best);
        return best;
    }
}
