package com.patrolline.vp;

import com.vp.plugin.ApplicationManager;
import com.vp.plugin.DiagramManager;
import com.vp.plugin.ExportDiagramAsImageOption;
import com.vp.plugin.ModelConvertionManager;
import com.vp.plugin.ProjectManager;
import com.vp.plugin.VPPlugin;
import com.vp.plugin.VPPluginCommandLineSupport;
import com.vp.plugin.VPPluginInfo;
import com.vp.plugin.diagram.IDiagramUIModel;
import com.vp.plugin.model.IProject;
import com.vp.plugin.model.factory.IModelElementFactory;

import java.io.File;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Set;

public class PatrolLineGeneratorPlugin implements VPPlugin, VPPluginCommandLineSupport {

    @Override
    public void loaded(VPPluginInfo info) {
        System.out.println("[PatrolLineVP] Plugin loaded: " + (info != null ? info.getPluginId() : "unknown"));
    }

    @Override
    public void unloaded() {
        System.out.println("[PatrolLineVP] Plugin unloaded.");
    }

    @Override
    public void invoke(String[] args) {
        System.out.println("[PatrolLineVP] invoke() started.");
        String mode = "chuong3";
        String specPath = "E:\\Unity\\Project\\Police-Simulation\\Docs\\VisualParadigm\\tools\\ch3_spec.json";
        String mmdDirPath = "E:\\Unity\\Project\\Police-Simulation\\Docs\\Class_Diagrams_PatrolLine\\mermaid";
        String outVppPath = "E:\\Unity\\Project\\Police-Simulation\\Docs\\VisualParadigm\\PatrolLine_UML_VP18.vpp";
        String outPngDir = "E:\\Unity\\Project\\Police-Simulation\\Docs\\VisualParadigm\\png";

        if (args != null) {
            for (int i = 0; i + 1 < args.length; i++) {
                if ("-mode".equals(args[i])) {
                    mode = stripQuotes(args[i + 1]);
                } else if ("-spec".equals(args[i])) {
                    specPath = stripQuotes(args[i + 1]);
                } else if ("-mmddir".equals(args[i])) {
                    mmdDirPath = stripQuotes(args[i + 1]);
                } else if ("-vpp".equals(args[i])) {
                    outVppPath = stripQuotes(args[i + 1]);
                } else if ("-pngdir".equals(args[i])) {
                    outPngDir = stripQuotes(args[i + 1]);
                }
            }
        }

        try {
            ApplicationManager app = ApplicationManager.instance();
            ProjectManager pm = app.getProjectManager();
            boolean created = pm.newProject();
            IProject project = pm.getProject();
            System.out.println("[PatrolLineVP] pm.newProject()=" + created + " mode=" + mode);
            project.setName("ch3all".equalsIgnoreCase(mode)
                    ? "PatrolLine_Chuong3_Full"
                    : ("mermaid11".equalsIgnoreCase(mode)
                    ? "PatrolLine_ClassDiagrams"
                    : ("seq9".equalsIgnoreCase(mode) ? "PatrolLine_SequenceDiagrams" : "PatrolLine_UML")));

            DiagramManager dm = app.getDiagramManager();
            ModelConvertionManager mcm = app.getModelConvertionManager();
            IModelElementFactory f = IModelElementFactory.instance();

            File pngDir = new File(outPngDir);
            pngDir.mkdirs();

            List<IDiagramUIModel> diagrams = new ArrayList<>();
            if ("ch3all".equalsIgnoreCase(mode)) {
                diagrams.addAll(Chapter3SpecBuilder.buildFromJson(dm, f, new File(specPath)));
            } else if ("mermaid11".equalsIgnoreCase(mode)) {
                String[] stems = new String[]{
                        "02_Inventory",
                        "03_Combat",
                        "04_Enemy",
                        "05_NPC",
                        "06_MinorCase",
                        "07_MajorCase",
                        "08_Criminal",
                        "09a_Interrogation_Pipeline",
                        "09b_Interrogation_RAG",
                        "09c_Interrogation_Data",
                        "11_Network"
                };
                File mmdDir = new File(mmdDirPath);
                for (String stem : stems) {
                    File mmdFile = new File(mmdDir, stem + ".mmd");
                    Set<String> excluded = "11_Network".equals(stem)
                            ? Collections.singleton("HostMigrationManager")
                            : Collections.emptySet();
                    diagrams.add(MermaidClassDiagramBuilder.buildFromFile(dm, f, mmdFile, stem, excluded));
                }
            } else if ("seq9".equalsIgnoreCase(mode)) {
                diagrams.addAll(ModuleSequenceDiagramBuilder.buildAll(dm, f));
            } else {
                diagrams.add(UseCaseBuilder.build(dm, f));
                diagrams.add(ClassDiagramBuilder.buildAnalysisEntities(dm, f));
                diagrams.add(SequenceDiagramBuilder.buildAnalysisSequence(dm, f));
                diagrams.add(StateDiagramBuilder.buildCaseAndSessionStates(dm, f));
                diagrams.add(ComponentDiagramBuilder.buildFiveLayerArch(dm, f));
                diagrams.add(ClassDiagramBuilder.buildRuntimeEntities(dm, f));
                diagrams.add(ClassDiagramBuilder.buildAiDesignClasses(dm, f));
                diagrams.add(SequenceDiagramBuilder.buildDesignExecuteTurn(dm, f));
                diagrams.add(StateDiagramBuilder.buildNpcStateMachine(dm, f));
            }

            ExportDiagramAsImageOption opt = new ExportDiagramAsImageOption(ExportDiagramAsImageOption.IMAGE_TYPE_PNG);
            for (IDiagramUIModel diag : diagrams) {
                dm.openDiagram(diag);
                File pngFile = new File(pngDir, diag.getName() + ".png");
                mcm.exportDiagramAsImage(diag, pngFile, opt);
                System.out.println("[PatrolLineVP] Exported PNG: " + pngFile.getName() + " size=" + pngFile.length());
            }

            File vppFile = new File(outVppPath);
            if (vppFile.getParentFile() != null) {
                vppFile.getParentFile().mkdirs();
            }
            boolean saved = pm.saveProjectAs(vppFile);
            System.out.println("[PatrolLineVP] Saved VPP=" + saved + " path=" + vppFile.getAbsolutePath() + " size=" + vppFile.length());
            if (!saved) {
                throw new IllegalStateException("pm.saveProjectAs returned false for " + vppFile.getAbsolutePath());
            }
        } catch (Throwable t) {
            System.err.println("[PatrolLineVP] ERROR: " + t.getMessage());
            t.printStackTrace();
            throw new RuntimeException(t);
        }
    }

    private static String stripQuotes(String s) {
        if (s == null) return "";
        String res = s.trim();
        if (res.length() >= 2 && res.startsWith("\"") && res.endsWith("\"")) {
            res = res.substring(1, res.length() - 1);
        }
        return res;
    }
}
