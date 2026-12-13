using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PoliceInterrogation.Editor
{
    public static partial class Case001AssetGenerator
    {
        private static CaseDefinitionSO PopulateCase001(bool overwrite, GenerationReport report)
        {
            string legacyCasePath = $"{Case001Path}/CASE_001.asset";
            string targetCasePath = $"{Case001Path}/Case001.asset";
            if (AssetDatabase.LoadAssetAtPath<CaseDefinitionSO>(legacyCasePath) != null &&
                AssetDatabase.LoadAssetAtPath<CaseDefinitionSO>(targetCasePath) == null)
            {
                AssetDatabase.MoveAsset(legacyCasePath, targetCasePath);
            }

            Dictionary<string, CaseFactSO> facts = CreateFacts(overwrite, report);
            Dictionary<string, EvidenceSO> evidence = CreateEvidence(overwrite, report, facts);
            Dictionary<string, DealSO> dealStubs = CreateDealStubs(overwrite, report);
            Dictionary<string, NPCProfileSO> npcs = CreateNPCs(overwrite, report, facts, evidence, dealStubs);
            ConfigureDeals(overwrite, npcs, facts, dealStubs);

            if (overwrite)
            {
                DeleteUnusedEvidenceAssets();
            }

            return GetOrCreateAsset<CaseDefinitionSO>(targetCasePath, "CASE_001", overwrite, report, c =>
            {
                c.SetDisplayTitleEditor("Syndicate: Drug Ring & Money Laundering");
                c.caseTitle = "Syndicate: Drug Ring & Money Laundering";
                c.description = "AI interrogation package for MajorCase_Syndicate (NPCs, Facts, Deals, and WorldObject Evidence).";

                c.npcs = new List<NPCProfileSO>(npcs.Values);
                c.facts = new List<CaseFactSO>(facts.Values);
                c.evidence = new List<EvidenceSO>(evidence.Values);
                c.deals = new List<DealSO>(dealStubs.Values);

                // Progression, locations, objectives, and endings are owned by MajorCaseData / MajorCaseSystem.
                c.initialNPCs = new List<NPCProfileSO>();
                c.initialLocationIds = new List<string>();
                c.initialPlayerResources = new PlayerResourceSetup
                {
                    initialCurrency = 0,
                    initialAbilities = new List<string>()
                };
                c.locations = new List<LocationData>();
                c.progression = new List<ProgressionRuleData>();
                c.objectives = new List<ObjectiveData>();
                c.endings = new List<EndingData>();
            });
        }

        private static void DeleteUnusedEvidenceAssets()
        {
            string[] obsoleteEvidence =
            {
                $"{Case001Path}/Evidence/E001_DealerDrugs.asset",
                $"{Case001Path}/Evidence/E003_EmployeeList.asset",
                $"{Case001Path}/Evidence/E004_RelationshipPhoto.asset",
                $"{Case001Path}/Evidence/E006_FinalBossEvidence.asset"
            };

            for (int i = 0; i < obsoleteEvidence.Length; i++)
            {
                if (AssetDatabase.LoadAssetAtPath<EvidenceSO>(obsoleteEvidence[i]) != null)
                {
                    AssetDatabase.DeleteAsset(obsoleteEvidence[i]);
                }
            }
        }

        private static Dictionary<string, CaseFactSO> CreateFacts(bool overwrite, GenerationReport report)
        {
            var map = new Dictionary<string, CaseFactSO>();

            void AddFact(
                string id,
                string title,
                FactCategory cat,
                string content,
                float imp,
                string[] keywords,
                StructuredValueType valType = StructuredValueType.None,
                string structKey = "",
                string exactValue = "",
                bool required = false)
            {
                map[id] = GetOrCreateAsset<CaseFactSO>($"{Case001Path}/Facts/{id}.asset", id, overwrite, report, f =>
                {
                    f.SetDisplayTitleEditor(title);
                    f.factTitle = title;
                    f.category = cat;
                    f.content = content;
                    f.importance = imp;
                    f.indexable = true;
                    f.keywords = new List<string>(keywords);
                    f.structuredValue = new StructuredFactValue
                    {
                        valueType = valType,
                        key = structKey,
                        exactValue = exactValue,
                        requiredForCompletion = required,
                        isConfigured = valType != StructuredValueType.None && !string.IsNullOrWhiteSpace(exactValue)
                    };
                });
            }

            // Core facts (bilingual EN + VI keywords, all structured values properly configured)
            AddFact("F001", "Dealer Identity", FactCategory.Identity,
                "The street informant confirms the drug dealer's identity and tells you where to track him down.",
                0.85f, new[] { "dealer", "seller", "supplier", "outskirts", "info", "lead", "ma tuy", "nguoi ban", "ngoai o", "dau moi", "thong tin", "vu an" });

            AddFact("F002", "Warehouse Location", FactCategory.Location,
                "The dealer reveals the goods are staged at the warehouse (Storage:Storage_Computer), watched by a night guard at the gate.",
                0.85f, new[] { "warehouse", "storage", "depot", "guard", "kho", "nha kho", "bai hang", "bao ve" },
                StructuredValueType.LocationReference, "warehouse_location_id", "Storage:Storage_Computer", true);

            AddFact("F003", "Warehouse Security Cameras", FactCategory.GeneralKnowledge,
                "The warehouse is equipped with security cameras recording all entries and exits near the storage area.",
                0.65f, new[] { "camera", "cctv", "warehouse", "may quay", "giam sat", "nha kho" });

            AddFact("F004", "CCTV Shows Man Moving Crates", FactCategory.Event,
                "The warehouse security cameras caught a man hauling crates every night, and the books are handled by an accountant downtown.",
                0.85f, new[] { "camera", "cctv", "man", "crates", "shipment", "accountant", "thung hang", "ke toan", "may quay" });

            AddFact("F005", "Man on CCTV Is the Bodyguard", FactCategory.Identity,
                "The man seen carrying crates on the warehouse security footage is the boss's personal bodyguard.",
                0.9f, new[] { "bodyguard", "camera", "cctv", "identification", "ve si", "nguoi dan ong" });

            AddFact("F006", "Company Office Address", FactCategory.Location,
                "The syndicate's shell company operates out of the mall office (Mall:Office 1:Computer).",
                0.85f, new[] { "office", "company", "headquarters", "mall", "van phong", "cong ty", "tru so" },
                StructuredValueType.LocationReference, "office_location_address", "Mall:Office 1:Computer", true);

            AddFact("F007", "Boss Has a Private Safe", FactCategory.Secret,
                "The boss keeps a private safe inside his office (Mall:Office 1:Computer) with sensitive records.",
                0.9f, new[] { "safe", "lockbox", "office", "documents", "ket sat", "van phong", "tai lieu" });

            AddFact("F008", "Safe Holds Financial Records", FactCategory.Financial,
                "Inside the office safe are the shell company's financial ledgers proving money laundering.",
                0.85f, new[] { "financial", "ledgers", "safe", "money laundering", "so sach", "tai chinh", "rua tien", "ket sat" });

            AddFact("F009", "Wife Knows the Safe Password", FactCategory.Secret,
                "Only the boss's wife in the residence district knows the password to open the office safe; the bodyguard also knows more than he admits.",
                0.9f, new[] { "password", "boss wife", "wife", "safe", "mat khau", "vo trum", "vo", "ket sat" });

            AddFact("F010", "Wife and Bodyguard Secret Affair", FactCategory.Relationship,
                "The boss's wife and his personal bodyguard are having a secret romantic affair.",
                0.9f, new[] { "affair", "secret relationship", "bodyguard", "boss wife", "ngoai tinh", "ve si", "vo trum" });

            AddFact("F011", "Safe Password", FactCategory.Secret,
                "The boss's wife gives up the exact password to unlock the office safe: 8492.",
                1.0f, new[] { "password", "code", "safe", "mat khau", "ma so", "ket sat" },
                StructuredValueType.Password, "safe_password", "8492", true);

            AddFact("F012", "Next Transaction Location", FactCategory.Location,
                "The bodyguard discloses that the next major drug transaction takes place tonight near the mall office (Mall:Office 1:Computer).",
                1.0f, new[] { "transaction", "meeting point", "shipment", "deal", "giao dich", "dia diem", "hen gap", "lo hang" },
                StructuredValueType.LocationReference, "next_transaction_location", "Mall:Office 1:Computer", true);

            AddFact("F013", "Boss Attends the Transaction", FactCategory.Event,
                "The boss Mr. Kane will personally attend tonight's transaction with his crew.",
                1.0f, new[] { "boss", "kane", "transaction", "sting", "trum", "ong trum", "giao dich" });

            AddFact("F014", "Documents Prove Money Laundering", FactCategory.Financial,
                "The financial ledgers recovered from the office safe prove a large-scale money laundering scheme.",
                1.0f, new[] { "money laundering", "financial", "documents", "ledgers", "rua tien", "so sach", "bang chung" });

            // Distractor / ambient facts (3 per NPC) to ground casual/small-talk queries in Hybrid RAG
            AddFact("F015", "Informant Alley Routine", FactCategory.GeneralKnowledge, "The informant usually hangs out near the bus stop behind the corner noodle stall, sleeps late, and plays cards in the afternoon.", 0.35f, new[] { "hangout", "noodle", "cards", "routine", "alley", "bus", "an uong", "choi bai", "cho o", "hang ngay", "quen" });
            AddFact("F016", "Informant Motorbike Brawl", FactCategory.Event, "Last week the informant argued with a motorbike taxi driver over a small debt and still complains about a bruised shoulder.", 0.32f, new[] { "argument", "shoulder", "taxi", "debt", "brawl", "xe om", "cai nhau", "dau vai", "no tien", "danh nhau" });
            AddFact("F017", "Informant Port Patrol Rumor", FactCategory.GeneralKnowledge, "The informant heard dock workers complaining that night patrols near the old harbor have gotten stricter recently.", 0.30f, new[] { "harbor", "dock", "patrol", "rumor", "port", "cang", "tuan tra", "tin don", "ban dem" });

            AddFact("F018", "Dealer Daytime Cover", FactCategory.GeneralKnowledge, "The dealer tells his neighbors that he earns a living reselling imported motorbike parts and secondhand phones.", 0.35f, new[] { "cover", "job", "parts", "phone", "neighbor", "nghe nghiep", "phu tung", "dien thoai", "ban ngay", "hang xom" });
            AddFact("F019", "Dealer Coffee Habit", FactCategory.GeneralKnowledge, "Every morning the dealer drinks iced black coffee at the street kiosk and often forgets to lock his delivery motorbike.", 0.32f, new[] { "coffee", "kiosk", "motorbike", "morning", "habit", "ca phe", "xe may", "buoi sang", "thoi quen" });
            AddFact("F020", "Dealer Landlord Dispute", FactCategory.Event, "The dealer has been arguing with his apartment landlord over overdue rent and complaints about loud music after midnight.", 0.30f, new[] { "landlord", "rent", "apartment", "music", "noise", "chu nha", "tien nha", "nhac to", "phong tro" });

            AddFact("F021", "Guard Shift Schedule", FactCategory.GeneralKnowledge, "The warehouse guard works the 8 PM to 6 AM night shift at the front gate and spends slow hours watching football clips on his phone.", 0.38f, new[] { "shift", "schedule", "night", "football", "gate", "ca truc", "gio lam", "bong da", "ban dem", "cong" });
            AddFact("F022", "Guard Stray Dog", FactCategory.GeneralKnowledge, "The guard regularly feeds a limping stray dog outside the warehouse fence using leftover rice packed in a plastic container.", 0.30f, new[] { "dog", "stray", "fence", "rice", "food", "cho hoang", "hang rao", "com thua", "cho an" });
            AddFact("F023", "Guard Flickering Floodlight", FactCategory.GeneralKnowledge, "The guard keeps complaining that the floodlight above the warehouse side gate has been flickering for two weeks awaiting repair.", 0.34f, new[] { "light", "floodlight", "broken", "gate", "repair", "den", "hong", "nhap nhay", "sua chua", "cong phu" });

            AddFact("F024", "Accountant Work Routine", FactCategory.GeneralKnowledge, "The accountant commutes by bus at 7:30 AM every morning, works at a cluttered corner desk, and always eats lunch alone.", 0.35f, new[] { "commute", "bus", "desk", "lunch", "routine", "xe buyt", "ban lam viec", "an trua", "thoi quen", "di lam" });
            AddFact("F025", "Accountant Son Piano", FactCategory.Relationship, "The accountant has an eight-year-old son in elementary school who takes piano lessons every Saturday morning.", 0.34f, new[] { "son", "child", "school", "piano", "saturday", "con trai", "hoc dan", "tieu hoc", "thu bay", "gia dinh" });
            AddFact("F026", "Accountant Herbal Tea", FactCategory.GeneralKnowledge, "Because of mild insomnia, the accountant avoids office coffee and keeps herbal tea packets in his desk drawer.", 0.30f, new[] { "tea", "coffee", "insomnia", "drawer", "sleep", "tra", "ca phe", "mat ngu", "ngan keo" });

            AddFact("F027", "Wife Boutique Shopping", FactCategory.GeneralKnowledge, "The boss's wife spends most weekday afternoons at downtown spas, hair salons, and designer clothing boutiques.", 0.35f, new[] { "spa", "salon", "shopping", "boutique", "afternoon", "mua sam", "lam dep", "quan ao", "buoi chieu" });
            AddFact("F028", "Wife Charity Gala", FactCategory.Event, "The boss's wife insists she attended a charity dinner at the Riverside Hotel on Thursday evening before returning home late.", 0.32f, new[] { "charity", "dinner", "hotel", "thursday", "alibi", "tu thien", "tiec", "khach san", "thu nam", "ngoai pham" });
            AddFact("F029", "Wife Marriage Distance", FactCategory.Relationship, "The boss's wife claims her husband rarely comes home before midnight and sleeps in a separate guest bedroom most nights.", 0.36f, new[] { "husband", "marriage", "bedroom", "midnight", "home", "chong", "hon nhan", "phong rieng", "nua dem", "ve muon" });

            AddFact("F030", "Bodyguard Gym Training", FactCategory.GeneralKnowledge, "The bodyguard trains with heavy weights for two hours every morning at a basement boxing gym and once worked as a nightclub bouncer.", 0.35f, new[] { "gym", "boxing", "weights", "bouncer", "training", "tap ta", "vo thuat", "bao ke", "tap luyen", "qua khu" });
            AddFact("F031", "Bodyguard Forearm Scar", FactCategory.GeneralKnowledge, "The bodyguard has an old knife scar on his left forearm from a bar brawl five years ago before he started working for the boss.", 0.32f, new[] { "scar", "arm", "knife", "bar", "fight", "vet seo", "canh tay", "dao", "quan bar", "danh nhau" });
            AddFact("F032", "Bodyguard Car Wash", FactCategory.GeneralKnowledge, "The bodyguard washes the boss's black sedan twice a week near the highway overpass and never lets anyone else drive it.", 0.30f, new[] { "car", "sedan", "wash", "highway", "driver", "xe hoi", "rua xe", "quoc lo", "lai xe" });

            return map;
        }

        private static Dictionary<string, EvidenceSO> CreateEvidence(
            bool overwrite,
            GenerationReport report,
            Dictionary<string, CaseFactSO> facts)
        {
            // Keep ONLY physical evidence matching MajorCase_Syndicate WorldObject nodes ("cctv" -> E002, "safe" -> E005).
            var map = new Dictionary<string, EvidenceSO>();

            map["E002"] = GetOrCreateAsset<EvidenceSO>($"{Case001Path}/Evidence/E002_WarehouseCCTV.asset", "E002", overwrite, report, e =>
            {
                e.SetDisplayTitleEditor("Warehouse CCTV Footage");
                e.evidenceTitle = "Warehouse CCTV Footage";
                e.evidenceType = EvidenceType.Video;
                e.publicDescription = "Video clip extracted from the warehouse CCTV security camera showing a man hauling crates at night.";
                e.sourceLocationId = "cctv";
                e.usesPlaceholderMedia = false;
                e.keywords = new List<string> { "camera", "cctv", "warehouse", "crates", "footage", "may quay", "nha kho" };
                e.relatedFacts = new List<CaseFactSO> { facts["F004"], facts["F005"] };
                e.analysisStages = new List<EvidenceAnalysisStage>();
                e.leverage = new List<EvidenceLeverage>();
                e.internalMetadataNotes = "Collected automatically when WorldObject node 'cctv' is inspected in MajorCaseSystem.";
            });

            map["E005"] = GetOrCreateAsset<EvidenceSO>($"{Case001Path}/Evidence/E005_FinancialDocuments.asset", "E005", overwrite, report, e =>
            {
                e.SetDisplayTitleEditor("Financial Ledgers from Safe");
                e.evidenceTitle = "Financial Ledgers from Safe";
                e.evidenceType = EvidenceType.Document;
                e.publicDescription = "Bundle of financial ledgers seized from the boss's office safe proving money laundering.";
                e.sourceLocationId = "safe";
                e.usesPlaceholderMedia = false;
                e.keywords = new List<string> { "documents", "safe", "ledgers", "money laundering", "so sach", "ket sat", "rua tien" };
                e.relatedFacts = new List<CaseFactSO> { facts["F014"] };
                e.analysisStages = new List<EvidenceAnalysisStage>();
                e.leverage = new List<EvidenceLeverage>();
                e.internalMetadataNotes = "Collected automatically when WorldObject node 'safe' is inspected in MajorCaseSystem.";
            });

            return map;
        }

        private static Dictionary<string, DealSO> CreateDealStubs(bool overwrite, GenerationReport report)
        {
            var map = new Dictionary<string, DealSO>();
            var specs = new[]
            {
                ("D001", "D001_SellDealerIdentity"),
                ("D002", "D002_DealerCooperation"),
                ("D003", "D003_GuardCameraAccess"),
                ("D004", "D004_ProtectAccountantFamily"),
                ("D005", "D005_WifeCooperation"),
                ("D006", "D006_BodyguardCooperation")
            };

            foreach (var s in specs)
            {
                map[s.Item1] = GetOrCreateAsset<DealSO>($"{Case001Path}/Deals/{s.Item2}.asset", s.Item1, overwrite, report, null);
            }
            return map;
        }

        private static Dictionary<string, NPCProfileSO> CreateNPCs(
            bool overwrite,
            GenerationReport report,
            Dictionary<string, CaseFactSO> facts,
            Dictionary<string, EvidenceSO> evidence,
            Dictionary<string, DealSO> deals)
        {
            var map = new Dictionary<string, NPCProfileSO>();

            ConditionSet DealFulfilledSet(DealSO deal) =>
                ConditionSet.FromSingleGroup(new ConditionData { type = ConditionType.DealFulfilled, deal = deal });

            ConditionSet NotDealFulfilledSet(DealSO deal) =>
                ConditionSet.FromSingleGroup(new ConditionData { type = ConditionType.DealFulfilled, deal = deal, negate = true });

            ConditionSet DealAcceptedSet(DealSO deal) =>
                ConditionSet.FromSingleGroup(new ConditionData { type = ConditionType.DealAccepted, deal = deal });

            ConditionSet NotDealAcceptedSet(DealSO deal) =>
                ConditionSet.FromSingleGroup(new ConditionData { type = ConditionType.DealAccepted, deal = deal, negate = true });

            // 1. Informant -> unlocks F001 via Money deal D001
            map["NPC_INFORMANT"] = GetOrCreateAsset<NPCProfileSO>($"{Case001Path}/NPCs/NPC_Informant.asset", "NPC_INFORMANT", overwrite, report, n =>
            {
                n.SetDisplayTitleEditor("Street Informant");
                n.displayName = "Street Informant";
                n.occupation = "Street user / opportunistic informant";
                n.personalityDescription = "Greedy, opportunistic, actively offers to sell intel for cash.";
                n.background = "Buys from the dealer and knows where the dealer operates, though he doesn't know the warehouse location.";
                n.motivation = "Make quick cash by selling tips.";
                n.speechStyle = "Casual, street-smart, transactional when negotiating a deal.";
                n.selfPronoun = "I";
                n.playerPronoun = "detective";
                n.traits = new List<NPCTrait> { NPCTrait.Greedy, NPCTrait.Opportunistic };
                n.personality = new PersonalityStats { toughness = 20, greed = 95 };
                n.initialPsychology = new PsychologyStats { fear = 20, trust = 15 };
                n.initiative = NegotiationInitiative.NPCInitiated;
                n.preferredBenefits = new List<DealBenefitType> { DealBenefitType.Money };
                n.availableDeals = new List<DealSO> { deals["D001"] };
                n.vulnerabilities = new List<VulnerabilityData>();

                n.knowledge = new List<KnowledgeEntry>
                {
                    new KnowledgeEntry
                    {
                        knowledgeId = "F001",
                        caseId = "CASE_001",
                        fact = facts["F001"],
                        knowledgeType = KnowledgeType.DirectKnowledge,
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "INF_F001_HINT", level = DisclosureLevel.Hint, content = "I know the dealer pushing around here, but a little cash helps jog my memory.", conditions = ConditionSet.Always() },
                            new DisclosureEntry { disclosureId = "INF_F001_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = DealFulfilledSet(deals["D001"]) }
                        }
                    },
                    new KnowledgeEntry { knowledgeId = "F015", caseId = "CASE_001", fact = facts["F015"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "INF_F015_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F016", caseId = "CASE_001", fact = facts["F016"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "INF_F016_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F017", caseId = "CASE_001", fact = facts["F017"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "INF_F017_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } }
                };
            });

            // 2. Dealer -> unlocks F002 (and F006) via SentenceReduction deal D002 (gated by MajorCase requires: informant)
            map["NPC_DEALER"] = GetOrCreateAsset<NPCProfileSO>($"{Case001Path}/NPCs/NPC_Dealer.asset", "NPC_DEALER", overwrite, report, n =>
            {
                n.SetDisplayTitleEditor("Dealer");
                n.displayName = "Dealer";
                n.occupation = "Street drug distributor";
                n.personalityDescription = "Evasive, manipulative, cooperates when offered a sentence reduction deal.";
                n.background = "Picks up product from the warehouse, recognizes the bodyguard on CCTV, and knows the shell office address.";
                n.motivation = "Avoid a heavy prison sentence.";
                n.speechStyle = "Defensive, evasive, calculating.";
                n.selfPronoun = "I";
                n.playerPronoun = "officer";
                n.traits = new List<NPCTrait> { NPCTrait.Evasive, NPCTrait.Manipulative };
                n.personality = new PersonalityStats { toughness = 55, greed = 65 };
                n.initialPsychology = new PsychologyStats { fear = 25, trust = 10 };
                n.initiative = NegotiationInitiative.PlayerInitiated;
                n.preferredBenefits = new List<DealBenefitType> { DealBenefitType.SentenceReduction };
                n.availableDeals = new List<DealSO> { deals["D002"] };
                n.vulnerabilities = new List<VulnerabilityData>();

                ConditionSet dealerDone = DealFulfilledSet(deals["D002"]);
                ConditionSet e002Presented = ConditionSet.FromSingleGroup(new ConditionData { type = ConditionType.EvidencePresented, evidence = evidence["E002"] });

                n.knowledge = new List<KnowledgeEntry>
                {
                    new KnowledgeEntry
                    {
                        knowledgeId = "F002",
                        caseId = "CASE_001",
                        fact = facts["F002"],
                        knowledgeType = KnowledgeType.DirectKnowledge,
                        coverStory = "I don't know anything about any warehouse.",
                        coverStoryConditions = NotDealFulfilledSet(deals["D002"]),
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "DLR_F002_HINT", level = DisclosureLevel.Hint, content = "There is a staging warehouse, sure, but I need a sentence reduction guarantee before I say where.", conditions = ConditionSet.Always() },
                            new DisclosureEntry { disclosureId = "DLR_F002_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = dealerDone }
                        }
                    },
                    new KnowledgeEntry
                    {
                        knowledgeId = "F005",
                        caseId = "CASE_001",
                        fact = facts["F005"],
                        knowledgeType = KnowledgeType.Witnessed,
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "DLR_F005_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = e002Presented }
                        }
                    },
                    new KnowledgeEntry
                    {
                        knowledgeId = "F006",
                        caseId = "CASE_001",
                        fact = facts["F006"],
                        knowledgeType = KnowledgeType.DirectKnowledge,
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "DLR_F006_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = dealerDone }
                        }
                    },
                    new KnowledgeEntry { knowledgeId = "F018", caseId = "CASE_001", fact = facts["F018"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "DLR_F018_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F019", caseId = "CASE_001", fact = facts["F019"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "DLR_F019_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F020", caseId = "CASE_001", fact = facts["F020"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "DLR_F020_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } }
                };
            });

            // 3. Guard -> unlocks F004 via Money deal D003 (gated by MajorCase requires: dealer)
            map["NPC_GUARD"] = GetOrCreateAsset<NPCProfileSO>($"{Case001Path}/NPCs/NPC_Guard.asset", "NPC_GUARD", overwrite, report, n =>
            {
                n.SetDisplayTitleEditor("Warehouse Guard");
                n.displayName = "Warehouse Guard";
                n.occupation = "Night-shift warehouse security guard";
                n.personalityDescription = "Greedy, pragmatic, and receptive to cash.";
                n.background = "Works the night shift at the warehouse. Not directly part of the syndicate, motivated by money.";
                n.motivation = "Cash and practical self-interest.";
                n.speechStyle = "Blunt, practical, talks straight about money.";
                n.selfPronoun = "I";
                n.playerPronoun = "detective";
                n.traits = new List<NPCTrait> { NPCTrait.Greedy, NPCTrait.Pragmatic };
                n.personality = new PersonalityStats { toughness = 35, greed = 90 };
                n.initialPsychology = new PsychologyStats { fear = 15, trust = 20 };
                n.initiative = NegotiationInitiative.Either;
                n.preferredBenefits = new List<DealBenefitType> { DealBenefitType.Money };
                n.availableDeals = new List<DealSO> { deals["D003"] };
                n.vulnerabilities = new List<VulnerabilityData>();
                n.dialogueExamples = new List<DialogueExample>
                {
                    new DialogueExample { exampleId = "GUARD_EX_1", strategy = DialogueStrategy.Evade, playerPrompt = "What shady business happens in this warehouse?", npcResponse = "I just watch the front gate for a paycheck. Whatever goes on inside isn't my business." }
                };

                n.knowledge = new List<KnowledgeEntry>
                {
                    new KnowledgeEntry
                    {
                        knowledgeId = "F003",
                        caseId = "CASE_001",
                        fact = facts["F003"],
                        knowledgeType = KnowledgeType.DirectKnowledge,
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "GRD_F003_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() }
                        }
                    },
                    new KnowledgeEntry
                    {
                        knowledgeId = "F004",
                        caseId = "CASE_001",
                        fact = facts["F004"],
                        knowledgeType = KnowledgeType.Witnessed,
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "GRD_F004_HINT", level = DisclosureLevel.Hint, content = "Someone brought crates into the warehouse at night; pay me and I'll tell you what the cameras caught.", conditions = ConditionSet.Always() },
                            new DisclosureEntry { disclosureId = "GRD_F004_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = DealFulfilledSet(deals["D003"]) }
                        }
                    },
                    new KnowledgeEntry { knowledgeId = "F021", caseId = "CASE_001", fact = facts["F021"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "GRD_F021_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F022", caseId = "CASE_001", fact = facts["F022"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "GRD_F022_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F023", caseId = "CASE_001", fact = facts["F023"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "GRD_F023_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } }
                };
            });

            // 4. Accountant -> unlocks F007/F008/F009/F010 via FamilyProtection deal D004 (gated by MajorCase requires: guard + cctv)
            map["NPC_ACCOUNTANT"] = GetOrCreateAsset<NPCProfileSO>($"{Case001Path}/NPCs/NPC_Accountant.asset", "NPC_ACCOUNTANT", overwrite, report, n =>
            {
                n.SetDisplayTitleEditor("Accountant");
                n.displayName = "Accountant";
                n.occupation = "Company accountant";
                n.personalityDescription = "Gentle, evasive, prioritizes his family's safety above all else.";
                n.background = "Handles bookkeeping for the shell company and knows about the office safe, but never knows the safe password.";
                n.motivation = "Keep his family safe.";
                n.speechStyle = "Polite, hesitant, defensive whenever family safety comes up.";
                n.selfPronoun = "I";
                n.playerPronoun = "detective";
                n.traits = new List<NPCTrait> { NPCTrait.Gentle, NPCTrait.Evasive, NPCTrait.FamilyProtective };
                n.personality = new PersonalityStats { toughness = 25, greed = 25 };
                n.initialPsychology = new PsychologyStats { fear = 40, trust = 15 };
                n.initiative = NegotiationInitiative.PlayerInitiated;
                n.preferredBenefits = new List<DealBenefitType> { DealBenefitType.FamilyProtection };
                n.availableDeals = new List<DealSO> { deals["D004"] };
                n.vulnerabilities = new List<VulnerabilityData>();
                n.dialogueExamples = new List<DialogueExample>
                {
                    new DialogueExample { exampleId = "ACC_EX_1", strategy = DialogueStrategy.Evade, playerPrompt = "Where does the boss keep documents?", npcResponse = "Please understand, detective, I only handle the routine ledgers assigned to me." }
                };

                ConditionSet accSafeCond = DealAcceptedSet(deals["D004"]);
                ConditionSet notAccSafe = NotDealAcceptedSet(deals["D004"]);

                n.knowledge = new List<KnowledgeEntry>
                {
                    new KnowledgeEntry
                    {
                        knowledgeId = "F007",
                        caseId = "CASE_001",
                        fact = facts["F007"],
                        knowledgeType = KnowledgeType.DirectKnowledge,
                        coverStory = "I only handle standard routine bookkeeping.",
                        coverStoryConditions = notAccSafe,
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "ACC_F007_HINT", level = DisclosureLevel.Hint, content = "The boss hides sensitive records in his office, but I won't risk my family unless you guarantee witness protection.", conditions = ConditionSet.Always() },
                            new DisclosureEntry { disclosureId = "ACC_F007_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = accSafeCond }
                        }
                    },
                    new KnowledgeEntry
                    {
                        knowledgeId = "F008",
                        caseId = "CASE_001",
                        fact = facts["F008"],
                        knowledgeType = KnowledgeType.DirectKnowledge,
                        coverStory = "I only handle standard routine bookkeeping.",
                        coverStoryConditions = notAccSafe,
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "ACC_F008_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = accSafeCond }
                        }
                    },
                    new KnowledgeEntry
                    {
                        knowledgeId = "F009",
                        caseId = "CASE_001",
                        fact = facts["F009"],
                        knowledgeType = KnowledgeType.Hearsay,
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "ACC_F009_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = accSafeCond }
                        }
                    },
                    new KnowledgeEntry
                    {
                        knowledgeId = "F010",
                        caseId = "CASE_001",
                        fact = facts["F010"],
                        knowledgeType = KnowledgeType.Witnessed,
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "ACC_F010_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = accSafeCond }
                        }
                    },
                    new KnowledgeEntry { knowledgeId = "F024", caseId = "CASE_001", fact = facts["F024"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "ACC_F024_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F025", caseId = "CASE_001", fact = facts["F025"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "ACC_F025_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F026", caseId = "CASE_001", fact = facts["F026"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "ACC_F026_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } }
                };
            });

            // 5. Wife -> unlocks F011 (Safe Password) via ReputationProtection deal D005 (gated by MajorCase requires: accountant)
            map["NPC_WIFE"] = GetOrCreateAsset<NPCProfileSO>($"{Case001Path}/NPCs/NPC_Wife.asset", "NPC_WIFE", overwrite, report, n =>
            {
                n.SetDisplayTitleEditor("Boss's Wife");
                n.displayName = "Boss's Wife";
                n.occupation = "Wife of the syndicate boss";
                n.personalityDescription = "Arrogant, evasive, fiercely protective of her public reputation.";
                n.background = "Knows her husband's office safe password and is having a secret affair with his bodyguard.";
                n.motivation = "Protect her personal reputation and privacy.";
                n.speechStyle = "Haughty, sarcastic, condescending.";
                n.selfPronoun = "I";
                n.playerPronoun = "detective";
                n.traits = new List<NPCTrait> { NPCTrait.Arrogant, NPCTrait.Evasive };
                n.personality = new PersonalityStats { toughness = 70, greed = 40 };
                n.initialPsychology = new PsychologyStats { fear = 15, trust = 10 };
                n.initiative = NegotiationInitiative.PlayerInitiated;
                n.preferredBenefits = new List<DealBenefitType> { DealBenefitType.ReputationProtection, DealBenefitType.CooperationAgreement };
                n.availableDeals = new List<DealSO> { deals["D005"] };
                n.vulnerabilities = new List<VulnerabilityData>();

                ConditionSet wifeDone = DealFulfilledSet(deals["D005"]);
                ConditionSet notWifeDone = NotDealFulfilledSet(deals["D005"]);

                n.knowledge = new List<KnowledgeEntry>
                {
                    new KnowledgeEntry
                    {
                        knowledgeId = "F010",
                        caseId = "CASE_001",
                        fact = facts["F010"],
                        knowledgeType = KnowledgeType.DirectKnowledge,
                        coverStory = "He and I are merely acquaintances.",
                        coverStoryConditions = notWifeDone,
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "WIFE_F010_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = wifeDone }
                        }
                    },
                    new KnowledgeEntry
                    {
                        knowledgeId = "F011",
                        caseId = "CASE_001",
                        fact = facts["F011"],
                        knowledgeType = KnowledgeType.DirectKnowledge,
                        coverStory = "I have nothing to do with my husband's safe.",
                        coverStoryConditions = notWifeDone,
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "WIFE_F011_PARTIAL", level = DisclosureLevel.Partial, content = "I can give you the safe password if you guarantee my private life and reputation stay out of the press.", conditions = ConditionSet.Always() },
                            new DisclosureEntry { disclosureId = "WIFE_F011_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = wifeDone }
                        }
                    },
                    new KnowledgeEntry { knowledgeId = "F027", caseId = "CASE_001", fact = facts["F027"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "WIFE_F027_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F028", caseId = "CASE_001", fact = facts["F028"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "WIFE_F028_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F029", caseId = "CASE_001", fact = facts["F029"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "WIFE_F029_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } }
                };
            });

            // 6. Bodyguard -> unlocks F012/F013 via CooperationAgreement deal D006 (gated by MajorCase requires: accountant)
            map["NPC_BODYGUARD"] = GetOrCreateAsset<NPCProfileSO>($"{Case001Path}/NPCs/NPC_Bodyguard.asset", "NPC_BODYGUARD", overwrite, report, n =>
            {
                n.SetDisplayTitleEditor("Bodyguard");
                n.displayName = "Bodyguard";
                n.occupation = "Boss's personal bodyguard";
                n.personalityDescription = "Tough, guarded, only cooperates if offered a formal cooperation deal.";
                n.background = "Trusted bodyguard who knows tonight's transaction schedule while hiding his affair with the boss's wife.";
                n.motivation = "Self-preservation and avoiding a long prison term.";
                n.speechStyle = "Terse, confrontational, guarded.";
                n.selfPronoun = "I";
                n.playerPronoun = "detective";
                n.maxResponseSentences = 2;
                n.traits = new List<NPCTrait> { NPCTrait.Tough, NPCTrait.Aggressive };
                n.personality = new PersonalityStats { toughness = 95, greed = 30 };
                n.initialPsychology = new PsychologyStats { fear = 10, trust = 5 };
                n.initiative = NegotiationInitiative.PlayerInitiated;
                n.preferredBenefits = new List<DealBenefitType> { DealBenefitType.CooperationAgreement, DealBenefitType.SentenceReduction };
                n.availableDeals = new List<DealSO> { deals["D006"] };
                n.vulnerabilities = new List<VulnerabilityData>();

                ConditionSet bgDone = DealFulfilledSet(deals["D006"]);
                ConditionSet notBgDone = NotDealFulfilledSet(deals["D006"]);

                n.knowledge = new List<KnowledgeEntry>
                {
                    new KnowledgeEntry
                    {
                        knowledgeId = "F012",
                        caseId = "CASE_001",
                        fact = facts["F012"],
                        knowledgeType = KnowledgeType.DirectKnowledge,
                        coverStory = "I have nothing to do with the boss's business.",
                        coverStoryConditions = notBgDone,
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "BG_F012_PARTIAL", level = DisclosureLevel.Partial, content = "There's a big shipment coming up tonight, but without a cooperation deal I won't name the spot.", conditions = ConditionSet.Always() },
                            new DisclosureEntry { disclosureId = "BG_F012_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = bgDone }
                        }
                    },
                    new KnowledgeEntry
                    {
                        knowledgeId = "F013",
                        caseId = "CASE_001",
                        fact = facts["F013"],
                        knowledgeType = KnowledgeType.DirectKnowledge,
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "BG_F013_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = bgDone }
                        }
                    },
                    new KnowledgeEntry { knowledgeId = "F030", caseId = "CASE_001", fact = facts["F030"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "BG_F030_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F031", caseId = "CASE_001", fact = facts["F031"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "BG_F031_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F032", caseId = "CASE_001", fact = facts["F032"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "BG_F032_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } }
                };
            });

            return map;
        }

        private static void ConfigureDeals(
            bool overwrite,
            Dictionary<string, NPCProfileSO> npcs,
            Dictionary<string, CaseFactSO> facts,
            Dictionary<string, DealSO> deals)
        {
            void SetDeal(string id, System.Action<DealSO> config)
            {
                DealSO d = deals[id];
                if (!overwrite && !string.IsNullOrWhiteSpace(d.dealTitle)) return;
                config(d);
                EditorUtility.SetDirty(d);
            }

            SetDeal("D001", d =>
            {
                d.SetDisplayTitleEditor("Buy Dealer Identity");
                d.dealTitle = "Buy Dealer Identity";
                d.targetNPC = npcs["NPC_INFORMANT"];
                d.initiative = NegotiationInitiative.NPCInitiated;
                d.benefitType = DealBenefitType.Money;
                d.triggerKeywords = new List<string> { "dealer", "money", "cash", "buy", "pay", "info", "lead", "tien", "mua tin", "tra tien", "thong tin", "vu an" };
                d.offerDescription = "The informant offers to sell the drug dealer's identity for cash.";
                d.initialPrice = 200;
                d.minimumPrice = 100;
                d.maximumPrice = 300;
                d.allowCounterOffer = true;
                d.triggerConditions = ConditionSet.Always();
                d.acceptanceConditions = ConditionSet.Always();
                d.fulfillmentConditions = ConditionSet.Always();
                d.authorizedFacts = new List<CaseFactSO> { facts["F001"] };
                d.rewards = new List<GameplayEffect> { new GameplayEffect { effectType = GameplayEffectType.AuthorizeFactDisclosure, targetAsset = facts["F001"], description = "Authorize disclosure of F001." } };
            });

            SetDeal("D002", d =>
            {
                d.SetDisplayTitleEditor("Dealer Cooperation Deal");
                d.dealTitle = "Dealer Cooperation Deal";
                d.targetNPC = npcs["NPC_DEALER"];
                d.initiative = NegotiationInitiative.PlayerInitiated;
                d.benefitType = DealBenefitType.SentenceReduction;
                d.triggerKeywords = new List<string> { "sentence", "reduction", "cooperate", "warehouse", "deal", "giam an", "khoan hong", "hop tac" };
                d.offerDescription = "Offer sentence reduction if the Dealer reveals the warehouse location.";
                d.triggerConditions = ConditionSet.Always();
                d.acceptanceConditions = ConditionSet.Always();
                d.fulfillmentConditions = ConditionSet.Always();
                d.authorizedFacts = new List<CaseFactSO> { facts["F002"], facts["F006"] };
                d.rewards = new List<GameplayEffect> { new GameplayEffect { effectType = GameplayEffectType.AuthorizeFactDisclosure, targetAsset = facts["F002"], description = "Authorize disclosure of warehouse location." } };
            });

            SetDeal("D003", d =>
            {
                d.SetDisplayTitleEditor("Warehouse Camera Access");
                d.dealTitle = "Warehouse Camera Access";
                d.targetNPC = npcs["NPC_GUARD"];
                d.initiative = NegotiationInitiative.Either;
                d.benefitType = DealBenefitType.Money;
                d.triggerKeywords = new List<string> { "camera", "money", "cash", "pay", "cctv", "tien", "tra tien" };
                d.offerDescription = "Pay the warehouse guard for what the security cameras caught.";
                d.initialPrice = 300;
                d.minimumPrice = 200;
                d.maximumPrice = 400;
                d.allowCounterOffer = true;
                d.triggerConditions = ConditionSet.Always();
                d.acceptanceConditions = ConditionSet.Always();
                d.fulfillmentConditions = ConditionSet.Always();
                d.authorizedFacts = new List<CaseFactSO> { facts["F003"], facts["F004"] };
                d.rewards = new List<GameplayEffect> { new GameplayEffect { effectType = GameplayEffectType.AuthorizeFactDisclosure, targetAsset = facts["F004"], description = "Authorize disclosure of warehouse CCTV testimony." } };
            });

            SetDeal("D004", d =>
            {
                d.SetDisplayTitleEditor("Protect Accountant's Family");
                d.dealTitle = "Protect Accountant's Family";
                d.targetNPC = npcs["NPC_ACCOUNTANT"];
                d.initiative = NegotiationInitiative.PlayerInitiated;
                d.benefitType = DealBenefitType.FamilyProtection;
                d.triggerKeywords = new List<string> { "family", "protect", "protection", "safe", "gia dinh", "bao ve", "an toan" };
                d.offerDescription = "Grant witness protection for the Accountant's family.";
                d.triggerConditions = ConditionSet.Always();
                d.acceptanceConditions = ConditionSet.Always();
                d.fulfillmentConditions = ConditionSet.Always();
                d.authorizedFacts = new List<CaseFactSO> { facts["F007"], facts["F008"], facts["F009"], facts["F010"] };
                d.rewards = new List<GameplayEffect> { new GameplayEffect { effectType = GameplayEffectType.AuthorizeFactDisclosure, targetAsset = facts["F007"], description = "Allow the Accountant to disclose office safe details." } };
            });

            SetDeal("D005", d =>
            {
                d.SetDisplayTitleEditor("Boss's Wife Cooperation");
                d.dealTitle = "Boss's Wife Cooperation";
                d.targetNPC = npcs["NPC_WIFE"];
                d.initiative = NegotiationInitiative.PlayerInitiated;
                d.benefitType = DealBenefitType.ReputationProtection;
                d.triggerKeywords = new List<string> { "password", "affair", "reputation", "privacy", "danh tieng", "bi mat", "rieng tu", "mat khau" };
                d.offerDescription = "Keep the affair scandal private in exchange for the office safe password.";
                d.triggerConditions = ConditionSet.Always();
                d.acceptanceConditions = ConditionSet.Always();
                d.fulfillmentConditions = ConditionSet.Always();
                d.authorizedFacts = new List<CaseFactSO> { facts["F011"] };
                d.rewards = new List<GameplayEffect> { new GameplayEffect { effectType = GameplayEffectType.AuthorizeFactDisclosure, targetAsset = facts["F011"], description = "Authorize disclosure of the safe password." } };
            });

            SetDeal("D006", d =>
            {
                d.SetDisplayTitleEditor("Bodyguard Cooperation Deal");
                d.dealTitle = "Bodyguard Cooperation Deal";
                d.targetNPC = npcs["NPC_BODYGUARD"];
                d.initiative = NegotiationInitiative.PlayerInitiated;
                d.benefitType = DealBenefitType.CooperationAgreement;
                d.triggerKeywords = new List<string> { "transaction", "affair", "cooperate", "deal", "hop tac", "thoa thuan", "giao dich" };
                d.offerDescription = "Offer a cooperation agreement in exchange for tonight's transaction details.";
                d.triggerConditions = ConditionSet.Always();
                d.acceptanceConditions = ConditionSet.Always();
                d.fulfillmentConditions = ConditionSet.Always();
                d.authorizedFacts = new List<CaseFactSO> { facts["F012"], facts["F013"] };
                d.rewards = new List<GameplayEffect> { new GameplayEffect { effectType = GameplayEffectType.AuthorizeFactDisclosure, targetAsset = facts["F012"], description = "Allow the Bodyguard to disclose tonight's transaction details." } };
            });
        }
    }
}
