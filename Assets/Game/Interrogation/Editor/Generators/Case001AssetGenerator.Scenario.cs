using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PoliceInterrogation.Editor
{
    public static partial class Case001AssetGenerator
    {
        private static CaseDefinitionSO PopulateCase001(bool overwrite, GenerationReport report)
        {
            // Preserve existing CASE_001.asset GUID by moving to Case001.asset if present.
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
            ConfigureDeals(overwrite, npcs, facts, evidence, dealStubs);

            return GetOrCreateAsset<CaseDefinitionSO>(targetCasePath, "CASE_001", overwrite, report, c =>
            {
                c.SetDisplayTitleEditor("Drug Trafficking & Money Laundering Ring");
                c.caseTitle = "Drug Trafficking & Money Laundering Ring";
                c.description = "Investigate a drug distribution network and money laundering operation run through a shell company.";

                c.npcs = new List<NPCProfileSO>(npcs.Values);
                c.facts = new List<CaseFactSO>(facts.Values);
                c.evidence = new List<EvidenceSO>(evidence.Values);
                c.deals = new List<DealSO>(dealStubs.Values);

                c.initialNPCs = new List<NPCProfileSO> { npcs["NPC_INFORMANT"] };
                c.initialLocationIds = new List<string> { "LOC_STREET_INFORMANT" };
                c.initialPlayerResources = new PlayerResourceSetup
                {
                    initialCurrency = 500,
                    initialAbilities = new List<string> { "ABILITY_WITNESS_PROTECTION" }
                };

                c.locations = BuildLocations(npcs, evidence);
                c.progression = BuildProgression(npcs, facts, evidence);
                c.objectives = BuildObjectives(facts, evidence);
                c.endings = BuildEndings(evidence);
            });
        }

        private static Dictionary<string, CaseFactSO> CreateFacts(bool overwrite, GenerationReport report)
        {
            var map = new Dictionary<string, CaseFactSO>();

            void AddFact(string id, string title, FactCategory cat, string content, float imp, string[] keywords,
                StructuredValueType valType = StructuredValueType.None, string structKey = "", bool required = false)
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
                        exactValue = string.Empty,
                        requiredForCompletion = required,
                        isConfigured = false
                    };
                });
            }

            AddFact("F001", "Dealer Identity", FactCategory.Identity, "The informant confirms that the local drug dealer operates on the outskirts of town.", 0.85f, new[] { "dealer", "seller", "supplier" });
            AddFact("F002", "Warehouse Location", FactCategory.Location, "The dealer reveals the warehouse location used to stage shipments.", 0.85f, new[] { "warehouse", "storage", "depot" }, StructuredValueType.LocationReference, "warehouse_location_id", true);
            AddFact("F003", "Warehouse Security Cameras", FactCategory.GeneralKnowledge, "The warehouse is equipped with security cameras recording all entries and exits.", 0.65f, new[] { "camera", "cctv", "warehouse" });
            AddFact("F004", "CCTV Shows Man Moving Crates", FactCategory.Event, "The CCTV footage shows a man carrying crates inside the warehouse.", 0.8f, new[] { "camera", "man", "crates", "shipment" });
            AddFact("F005", "Man on CCTV Is the Bodyguard", FactCategory.Identity, "The man seen in the security camera footage is the boss's personal bodyguard.", 0.9f, new[] { "bodyguard", "camera", "identification" });
            AddFact("F006", "Company Office Address", FactCategory.Location, "The ring's shell company operates out of the office address reported by the dealer.", 0.85f, new[] { "office", "company", "headquarters" }, StructuredValueType.LocationReference, "office_location_address", true);
            AddFact("F007", "Boss Has a Private Safe", FactCategory.Secret, "The boss keeps a private safe inside his office.", 0.9f, new[] { "safe", "lockbox", "office", "documents" });
            AddFact("F008", "Safe Holds Financial Records", FactCategory.Financial, "Inside the safe are the company's key financial ledgers and records.", 0.85f, new[] { "financial", "ledgers", "safe" });
            AddFact("F009", "Wife Knows the Safe Password", FactCategory.Secret, "Only the boss's wife knows the password to open the office safe.", 0.9f, new[] { "password", "boss wife", "safe" });
            AddFact("F010", "Wife and Bodyguard Secret Affair", FactCategory.Relationship, "The boss's wife and his bodyguard are having a secret romantic affair.", 0.9f, new[] { "affair", "secret relationship", "bodyguard", "boss wife" });
            AddFact("F011", "Safe Password", FactCategory.Secret, "The boss's wife revealed the exact password to unlock the office safe.", 1.0f, new[] { "password", "code", "safe" }, StructuredValueType.Password, "safe_password", true);
            AddFact("F012", "Next Transaction Location", FactCategory.Location, "The bodyguard disclosed the location of the next major drug transaction.", 1.0f, new[] { "transaction", "meeting point", "shipment" }, StructuredValueType.LocationReference, "next_transaction_location", true);
            AddFact("F013", "Boss Attends the Transaction", FactCategory.Event, "The boss will personally attend the upcoming transaction in person.", 1.0f, new[] { "boss", "transaction", "sting" });
            AddFact("F014", "Documents Prove Money Laundering", FactCategory.Financial, "The records recovered from the safe prove a large-scale money laundering scheme.", 1.0f, new[] { "money laundering", "financial", "documents" });

            // Distractor / ambient facts (3 per NPC) to ground casual/small-talk queries in Hybrid RAG and reduce hallucinations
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
            var map = new Dictionary<string, EvidenceSO>();

            map["E001"] = GetOrCreateAsset<EvidenceSO>($"{Case001Path}/Evidence/E001_DealerDrugs.asset", "E001", overwrite, report, e =>
            {
                e.SetDisplayTitleEditor("Drugs in Dealer's Hideout");
                e.evidenceTitle = "Drugs in Dealer's Hideout";
                e.evidenceType = EvidenceType.PhysicalObject;
                e.publicDescription = "Narcotics seized at the dealer's residence.";
                e.sourceLocationId = "LOC_DEALER_HIDEOUT";
                e.usesPlaceholderMedia = true;
                e.keywords = new List<string> { "drugs", "narcotics", "dealer" };
                e.relatedFacts = new List<CaseFactSO> { facts["F001"] };
                e.internalMetadataNotes = "Use to pressure the Dealer into considering deal D002.";
            });

            map["E002"] = GetOrCreateAsset<EvidenceSO>($"{Case001Path}/Evidence/E002_WarehouseCCTV.asset", "E002", overwrite, report, e =>
            {
                e.SetDisplayTitleEditor("Warehouse Security Footage");
                e.evidenceTitle = "Warehouse Security Footage";
                e.evidenceType = EvidenceType.Video;
                e.publicDescription = "Video clip extracted from the warehouse CCTV security system.";
                e.sourceLocationId = "LOC_WAREHOUSE";
                e.usesPlaceholderMedia = true;
                e.keywords = new List<string> { "camera", "cctv", "warehouse" };
                e.relatedFacts = new List<CaseFactSO> { facts["F004"], facts["F005"] };
                e.analysisStages = new List<EvidenceAnalysisStage>
                {
                    new EvidenceAnalysisStage
                    {
                        stageId = "STAGE_UNIDENTIFIED",
                        publicTitle = "Unidentified Man",
                        publicObservation = "An unidentified man is carrying crates into the warehouse."
                    }
                };
            });

            map["E003"] = GetOrCreateAsset<EvidenceSO>($"{Case001Path}/Evidence/E003_EmployeeList.asset", "E003", overwrite, report, e =>
            {
                e.SetDisplayTitleEditor("Employee Roster");
                e.evidenceTitle = "Employee Roster";
                e.evidenceType = EvidenceType.Document;
                e.publicDescription = "Personnel roster recovered at the company office, identifying the accountant.";
                e.sourceLocationId = "LOC_COMPANY_OFFICE";
                e.usesPlaceholderMedia = true;
                e.keywords = new List<string> { "roster", "staff", "office", "accountant" };
            });

            map["E004"] = GetOrCreateAsset<EvidenceSO>($"{Case001Path}/Evidence/E004_RelationshipPhoto.asset", "E004", overwrite, report, e =>
            {
                e.SetDisplayTitleEditor("Photo of Bodyguard & Woman");
                e.evidenceTitle = "Photo of Bodyguard & Woman";
                e.evidenceType = EvidenceType.Photograph;
                e.publicDescription = "Candid photograph taken inside the office showing an intimate moment between two people.";
                e.sourceLocationId = "LOC_COMPANY_OFFICE";
                e.usesPlaceholderMedia = true;
                e.keywords = new List<string> { "photo", "affair", "intimate", "bodyguard" };
                e.relatedFacts = new List<CaseFactSO> { facts["F010"] };
                e.analysisStages = new List<EvidenceAnalysisStage>
                {
                    new EvidenceAnalysisStage
                    {
                        stageId = "STAGE_UNIDENTIFIED",
                        publicTitle = "Bodyguard and Unidentified Woman",
                        publicObservation = "The bodyguard is kissing an unidentified woman."
                    },
                    new EvidenceAnalysisStage
                    {
                        stageId = "STAGE_IDENTIFIED",
                        publicTitle = "Bodyguard and Boss's Wife",
                        publicObservation = "The woman in the intimate photo with the bodyguard is identified as the boss's wife.",
                        requiredDiscoveredFacts = new List<CaseFactSO> { facts["F010"] },
                        analysisConditions = ConditionSet.FromSingleGroup(new ConditionData
                        {
                            type = ConditionType.FactDiscovered,
                            fact = facts["F010"],
                            minimumDisclosureLevel = DisclosureLevel.Hint
                        })
                    }
                };
                e.internalMetadataNotes = "Do not reveal the woman's identity before F010 is discovered.";
            });

            map["E005"] = GetOrCreateAsset<EvidenceSO>($"{Case001Path}/Evidence/E005_FinancialDocuments.asset", "E005", overwrite, report, e =>
            {
                e.SetDisplayTitleEditor("Financial Records from Safe");
                e.evidenceTitle = "Financial Records from Safe";
                e.evidenceType = EvidenceType.Document;
                e.publicDescription = "Bundle of financial ledgers seized from the boss's private safe.";
                e.sourceLocationId = "LOC_SAFE_ROOM";
                e.usesPlaceholderMedia = true;
                e.keywords = new List<string> { "documents", "safe", "money laundering" };
                e.relatedFacts = new List<CaseFactSO> { facts["F014"] };
            });

            map["E006"] = GetOrCreateAsset<EvidenceSO>($"{Case001Path}/Evidence/E006_FinalBossEvidence.asset", "E006", overwrite, report, e =>
            {
                e.SetDisplayTitleEditor("Sting Arrest Evidence");
                e.evidenceTitle = "Sting Arrest Evidence";
                e.evidenceType = EvidenceType.DigitalRecord;
                e.publicDescription = "Scene file catching the boss red-handed at the final transaction.";
                e.sourceLocationId = "LOC_FINAL_MEETING";
                e.usesPlaceholderMedia = true;
                e.keywords = new List<string> { "boss", "sting", "transaction" };
                e.relatedFacts = new List<CaseFactSO> { facts["F012"], facts["F013"] };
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

            ConditionSet EvidencePresentedSet(EvidenceSO ev, NPCProfileSO npc = null) =>
                ConditionSet.FromSingleGroup(new ConditionData { type = ConditionType.EvidencePresented, evidence = ev, targetNPC = npc });

            // 1. Guard
            map["NPC_GUARD"] = GetOrCreateAsset<NPCProfileSO>($"{Case001Path}/NPCs/NPC_Guard.asset", "NPC_GUARD", overwrite, report, n =>
            {
                n.SetDisplayTitleEditor("Warehouse Guard");
                n.displayName = "Warehouse Guard";
                n.occupation = "Night-shift warehouse security guard";
                n.personalityDescription = "Greedy, pragmatic, and receptive to flattery or cash.";
                n.background = "Works the night shift at the warehouse. Not directly part of the syndicate, but motivated by money.";
                n.motivation = "Cash and practical self-interest.";
                n.speechStyle = "Blunt, practical, talks straight about money.";
                n.selfPronoun = "I";
                n.playerPronoun = "detective";
                n.traits = new List<NPCTrait> { NPCTrait.Greedy, NPCTrait.Pragmatic };
                n.personality = new PersonalityStats { toughness = 35, greed = 90 };
                n.initialPsychology = new PsychologyStats { fear = 15, trust = 20 };
                n.initiative = NegotiationInitiative.PlayerInitiated;
                n.preferredBenefits = new List<DealBenefitType> { DealBenefitType.Money, DealBenefitType.CooperationAgreement };
                n.availableDeals = new List<DealSO> { deals["D003"] };
                n.dialogueExamples = new List<DialogueExample>
                {
                    new DialogueExample { exampleId = "GUARD_EX_1", strategy = DialogueStrategy.Evade, playerPrompt = "What shady business happens in this warehouse?", npcResponse = "I just watch the front gate for a paycheck. Whatever goes on inside isn't my business." }
                };

                var cameraAccessCond = DealFulfilledSet(deals["D003"]);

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
                            new DisclosureEntry { disclosureId = "GRD_F004_HINT", level = DisclosureLevel.Hint, content = "Someone brought crates into the warehouse that night; the CCTV recorder probably still has it.", conditions = ConditionSet.Always() },
                            new DisclosureEntry { disclosureId = "GRD_F004_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = cameraAccessCond }
                        }
                    },
                    new KnowledgeEntry { knowledgeId = "F021", caseId = "CASE_001", fact = facts["F021"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "GRD_F021_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F022", caseId = "CASE_001", fact = facts["F022"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "GRD_F022_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F023", caseId = "CASE_001", fact = facts["F023"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "GRD_F023_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } }
                };
            });

            // 2. Accountant (NEVER F011!)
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
                n.dialogueExamples = new List<DialogueExample>
                {
                    new DialogueExample { exampleId = "ACC_EX_1", strategy = DialogueStrategy.Evade, playerPrompt = "Where does the boss keep documents?", npcResponse = "Please understand, detective, I only handle the routine ledgers assigned to me." }
                };

                ConditionSet accSafeCond = ConditionSet.FromSingleGroup(
                    new ConditionData { type = ConditionType.DealAccepted, deal = deals["D004"] });

                ConditionSet accFollowupCond = ConditionSet.FromSingleGroup(
                    new ConditionData { type = ConditionType.FactDiscovered, fact = facts["F007"], minimumDisclosureLevel = DisclosureLevel.Hint },
                    new ConditionData { type = ConditionType.DealAccepted, deal = deals["D004"] });

                ConditionSet notAccSafe = ConditionSet.FromSingleGroup(
                    new ConditionData { type = ConditionType.DealAccepted, deal = deals["D004"], negate = true });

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
                            new DisclosureEntry { disclosureId = "ACC_F007_HINT", level = DisclosureLevel.Hint, content = "The boss has a private place in his office where he hides sensitive records.", conditions = ConditionSet.Always() },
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
                            new DisclosureEntry { disclosureId = "ACC_F009_PARTIAL", level = DisclosureLevel.Partial, content = "I don't know the password, I only heard someone very close in his family holds it.", conditions = accSafeCond },
                            new DisclosureEntry { disclosureId = "ACC_F009_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = accFollowupCond }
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
                            new DisclosureEntry { disclosureId = "ACC_F010_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = accFollowupCond }
                        }
                    },
                    new KnowledgeEntry { knowledgeId = "F024", caseId = "CASE_001", fact = facts["F024"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "ACC_F024_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F025", caseId = "CASE_001", fact = facts["F025"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "ACC_F025_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F026", caseId = "CASE_001", fact = facts["F026"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "ACC_F026_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } }
                };
            });

            // 3. Bodyguard
            map["NPC_BODYGUARD"] = GetOrCreateAsset<NPCProfileSO>($"{Case001Path}/NPCs/NPC_Bodyguard.asset", "NPC_BODYGUARD", overwrite, report, n =>
            {
                n.SetDisplayTitleEditor("Bodyguard");
                n.displayName = "Bodyguard";
                n.occupation = "Boss's personal bodyguard";
                n.personalityDescription = "Tough, aggressive, only shaken when confronted with identified photo E004.";
                n.background = "Trusted bodyguard who knows the next transaction schedule while hiding his secret affair with the boss's wife.";
                n.motivation = "Self-preservation and protecting his standing.";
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
                n.vulnerabilities = new List<VulnerabilityData>
                {
                    new VulnerabilityData
                    {
                        vulnerabilityId = "VUL_BODYGUARD_AFFAIR",
                        vulnerabilityType = VulnerabilityType.SecretRelationship,
                        description = "Fears exposure of his affair with the boss's wife when confronted with identified E004.",
                        sensitivity = 0.85f,
                        relatedEvidence = new List<EvidenceSO> { evidence["E004"] },
                        relatedKeywords = new List<string> { "affair", "photo", "intimate" },
                        relatedDeals = new List<DealSO> { deals["D006"] },
                        fearImpactModifier = 1.6f
                    }
                };

                ConditionSet bgE004Presented = ConditionSet.FromSingleGroup(
                    new ConditionData { type = ConditionType.EvidencePresented, evidence = evidence["E004"] });

                ConditionSet bgE004Ready = ConditionSet.FromSingleGroup(
                    new ConditionData { type = ConditionType.EvidenceAnalyzed, evidence = evidence["E004"], requiredStageId = "STAGE_IDENTIFIED" },
                    new ConditionData { type = ConditionType.EvidencePresented, evidence = evidence["E004"] });

                ConditionSet bgTransCond = ConditionSet.FromSingleGroup(
                    new ConditionData { type = ConditionType.EvidenceAnalyzed, evidence = evidence["E004"], requiredStageId = "STAGE_IDENTIFIED" },
                    new ConditionData { type = ConditionType.EvidencePresented, evidence = evidence["E004"] },
                    new ConditionData { type = ConditionType.DealFulfilled, deal = deals["D006"] });

                ConditionSet notBgTrans = ConditionSet.FromSingleGroup(
                    new ConditionData { type = ConditionType.DealFulfilled, deal = deals["D006"], negate = true });

                n.knowledge = new List<KnowledgeEntry>
                {
                    new KnowledgeEntry
                    {
                        knowledgeId = "F002",
                        caseId = "CASE_001",
                        fact = facts["F002"],
                        knowledgeType = KnowledgeType.DirectKnowledge,
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "BG_F002_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = bgTransCond }
                        }
                    },
                    new KnowledgeEntry
                    {
                        knowledgeId = "F010",
                        caseId = "CASE_001",
                        fact = facts["F010"],
                        knowledgeType = KnowledgeType.DirectKnowledge,
                        coverStory = "I have nothing to do with the boss's business.",
                        coverStoryConditions = notBgTrans,
                        coverStoryContradictions = new List<EvidenceSO> { evidence["E004"] },
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "BG_F010_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = bgE004Presented }
                        }
                    },
                    new KnowledgeEntry
                    {
                        knowledgeId = "F012",
                        caseId = "CASE_001",
                        fact = facts["F012"],
                        knowledgeType = KnowledgeType.DirectKnowledge,
                        coverStory = "I have nothing to do with the boss's business.",
                        coverStoryConditions = notBgTrans,
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "BG_F012_PARTIAL", level = DisclosureLevel.Partial, content = "There's a big shipment coming up, but without a signed cooperation deal I won't name the spot.", conditions = bgE004Ready },
                            new DisclosureEntry { disclosureId = "BG_F012_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = bgTransCond }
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
                            new DisclosureEntry { disclosureId = "BG_F013_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = bgTransCond }
                        }
                    },
                    new KnowledgeEntry { knowledgeId = "F030", caseId = "CASE_001", fact = facts["F030"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "BG_F030_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F031", caseId = "CASE_001", fact = facts["F031"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "BG_F031_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F032", caseId = "CASE_001", fact = facts["F032"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "BG_F032_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } }
                };
            });

            // 4. Dealer
            map["NPC_DEALER"] = GetOrCreateAsset<NPCProfileSO>($"{Case001Path}/NPCs/NPC_Dealer.asset", "NPC_DEALER", overwrite, report, n =>
            {
                n.SetDisplayTitleEditor("Dealer");
                n.displayName = "Dealer";
                n.occupation = "Street drug distributor";
                n.personalityDescription = "Evasive, manipulative, reacts when confronted with seized drugs and offered sentence reduction.";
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

                ConditionSet dealerWhCond = ConditionSet.FromSingleGroup(
                    new ConditionData { type = ConditionType.EvidencePresented, evidence = evidence["E001"] },
                    new ConditionData { type = ConditionType.DealFulfilled, deal = deals["D002"] });

                ConditionSet notDealerWh = ConditionSet.FromSingleGroup(
                    new ConditionData { type = ConditionType.DealFulfilled, deal = deals["D002"], negate = true });

                ConditionSet e002Presented = EvidencePresentedSet(evidence["E002"]);

                n.knowledge = new List<KnowledgeEntry>
                {
                    new KnowledgeEntry
                    {
                        knowledgeId = "F002",
                        caseId = "CASE_001",
                        fact = facts["F002"],
                        knowledgeType = KnowledgeType.DirectKnowledge,
                        coverStory = "I don't know anything about any warehouse.",
                        coverStoryConditions = notDealerWh,
                        coverStoryContradictions = new List<EvidenceSO> { evidence["E001"] },
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "DLR_F002_HINT", level = DisclosureLevel.Hint, content = "There's a drop-off spot on the edge of town, but I need a sentence reduction guarantee first.", conditions = EvidencePresentedSet(evidence["E001"]) },
                            new DisclosureEntry { disclosureId = "DLR_F002_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = dealerWhCond }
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
                            new DisclosureEntry { disclosureId = "DLR_F006_PARTIAL", level = DisclosureLevel.Partial, content = "That bodyguard frequently comes and goes from a shell company office downtown.", conditions = e002Presented },
                            new DisclosureEntry { disclosureId = "DLR_F006_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = e002Presented }
                        }
                    },
                    new KnowledgeEntry { knowledgeId = "F018", caseId = "CASE_001", fact = facts["F018"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "DLR_F018_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F019", caseId = "CASE_001", fact = facts["F019"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "DLR_F019_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F020", caseId = "CASE_001", fact = facts["F020"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "DLR_F020_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } }
                };
            });

            // 5. Informant
            map["NPC_INFORMANT"] = GetOrCreateAsset<NPCProfileSO>($"{Case001Path}/NPCs/NPC_Informant.asset", "NPC_INFORMANT", overwrite, report, n =>
            {
                n.SetDisplayTitleEditor("Street Informant");
                n.displayName = "Street Informant";
                n.occupation = "Street user / opportunistic informant";
                n.personalityDescription = "Greedy, opportunistic, actively offers to sell intel for cash.";
                n.background = "Buys from the dealer and knows his identity, though he doesn't know the warehouse location.";
                n.motivation = "Make quick cash by selling tips.";
                n.speechStyle = "Casual, transactional, always naming a price.";
                n.selfPronoun = "I";
                n.playerPronoun = "detective";
                n.traits = new List<NPCTrait> { NPCTrait.Greedy, NPCTrait.Opportunistic };
                n.personality = new PersonalityStats { toughness = 20, greed = 95 };
                n.initialPsychology = new PsychologyStats { fear = 20, trust = 15 };
                n.initiative = NegotiationInitiative.NPCInitiated;
                n.preferredBenefits = new List<DealBenefitType> { DealBenefitType.Money };
                n.availableDeals = new List<DealSO> { deals["D001"] };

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
                            new DisclosureEntry { disclosureId = "INF_F001_HINT", level = DisclosureLevel.Hint, content = "I know the guy pushing around here, but a little cash helps jog my memory.", conditions = ConditionSet.Always() },
                            new DisclosureEntry { disclosureId = "INF_F001_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = DealFulfilledSet(deals["D001"]) }
                        }
                    },
                    new KnowledgeEntry { knowledgeId = "F015", caseId = "CASE_001", fact = facts["F015"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "INF_F015_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F016", caseId = "CASE_001", fact = facts["F016"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "INF_F016_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F017", caseId = "CASE_001", fact = facts["F017"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "INF_F017_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } }
                };
            });

            // 6. Wife (never knows F012/F013)
            map["NPC_WIFE"] = GetOrCreateAsset<NPCProfileSO>($"{Case001Path}/NPCs/NPC_Wife.asset", "NPC_WIFE", overwrite, report, n =>
            {
                n.SetDisplayTitleEditor("Boss's Wife");
                n.displayName = "Boss's Wife";
                n.occupation = "Wife of the syndicate boss";
                n.personalityDescription = "Arrogant, evasive, terrified of public disgrace if affair photo E004 leaks.";
                n.background = "Knows her husband's office safe password and is having a secret affair with his bodyguard.";
                n.motivation = "Protect her personal reputation.";
                n.speechStyle = "Haughty, sarcastic, condescending.";
                n.selfPronoun = "I";
                n.playerPronoun = "detective";
                n.traits = new List<NPCTrait> { NPCTrait.Arrogant, NPCTrait.Evasive };
                n.personality = new PersonalityStats { toughness = 70, greed = 40 };
                n.initialPsychology = new PsychologyStats { fear = 15, trust = 10 };
                n.initiative = NegotiationInitiative.PlayerInitiated;
                n.preferredBenefits = new List<DealBenefitType> { DealBenefitType.ReputationProtection, DealBenefitType.CooperationAgreement };
                n.availableDeals = new List<DealSO> { deals["D005"] };
                n.vulnerabilities = new List<VulnerabilityData>
                {
                    new VulnerabilityData
                    {
                        vulnerabilityId = "VUL_WIFE_AFFAIR",
                        vulnerabilityType = VulnerabilityType.ReputationRisk,
                        description = "Fears public scandal over her affair with the bodyguard when shown identified E004.",
                        sensitivity = 0.9f,
                        relatedEvidence = new List<EvidenceSO> { evidence["E004"] },
                        relatedKeywords = new List<string> { "affair", "password" },
                        relatedDeals = new List<DealSO> { deals["D005"] },
                        fearImpactModifier = 1.5f
                    }
                };

                ConditionSet wifeE004Ready = ConditionSet.FromSingleGroup(
                    new ConditionData { type = ConditionType.EvidenceAnalyzed, evidence = evidence["E004"], requiredStageId = "STAGE_IDENTIFIED" },
                    new ConditionData { type = ConditionType.EvidencePresented, evidence = evidence["E004"] });

                ConditionSet wifePasswordCond = ConditionSet.FromSingleGroup(
                    new ConditionData { type = ConditionType.EvidenceAnalyzed, evidence = evidence["E004"], requiredStageId = "STAGE_IDENTIFIED" },
                    new ConditionData { type = ConditionType.EvidencePresented, evidence = evidence["E004"] },
                    new ConditionData { type = ConditionType.DealFulfilled, deal = deals["D005"] });

                ConditionSet notWifeReady = ConditionSet.FromSingleGroup(
                    new ConditionData { type = ConditionType.EvidencePresented, evidence = evidence["E004"], negate = true });

                n.knowledge = new List<KnowledgeEntry>
                {
                    new KnowledgeEntry
                    {
                        knowledgeId = "F007",
                        caseId = "CASE_001",
                        fact = facts["F007"],
                        knowledgeType = KnowledgeType.DirectKnowledge,
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "WIFE_F007_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = wifeE004Ready }
                        }
                    },
                    new KnowledgeEntry
                    {
                        knowledgeId = "F009",
                        caseId = "CASE_001",
                        fact = facts["F009"],
                        knowledgeType = KnowledgeType.DirectKnowledge,
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "WIFE_F009_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = wifeE004Ready }
                        }
                    },
                    new KnowledgeEntry
                    {
                        knowledgeId = "F010",
                        caseId = "CASE_001",
                        fact = facts["F010"],
                        knowledgeType = KnowledgeType.DirectKnowledge,
                        coverStory = "He and I are merely acquaintances.",
                        coverStoryConditions = notWifeReady,
                        coverStoryContradictions = new List<EvidenceSO> { evidence["E004"] },
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "WIFE_F010_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = wifeE004Ready }
                        }
                    },
                    new KnowledgeEntry
                    {
                        knowledgeId = "F011",
                        caseId = "CASE_001",
                        fact = facts["F011"],
                        knowledgeType = KnowledgeType.DirectKnowledge,
                        coverStory = "I have nothing to do with that safe.",
                        coverStoryConditions = notWifeReady,
                        disclosures = new List<DisclosureEntry>
                        {
                            new DisclosureEntry { disclosureId = "WIFE_F011_PARTIAL", level = DisclosureLevel.Partial, content = "I can give you the password if you guarantee my private life stays out of the press.", conditions = wifeE004Ready },
                            new DisclosureEntry { disclosureId = "WIFE_F011_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = wifePasswordCond }
                        }
                    },
                    new KnowledgeEntry { knowledgeId = "F027", caseId = "CASE_001", fact = facts["F027"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "WIFE_F027_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F028", caseId = "CASE_001", fact = facts["F028"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "WIFE_F028_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } },
                    new KnowledgeEntry { knowledgeId = "F029", caseId = "CASE_001", fact = facts["F029"], knowledgeType = KnowledgeType.DirectKnowledge, disclosures = new List<DisclosureEntry> { new DisclosureEntry { disclosureId = "WIFE_F029_FULL", level = DisclosureLevel.Full, useCanonicalContent = true, conditions = ConditionSet.Always() } } }
                };
            });

            return map;
        }

        private static void ConfigureDeals(
            bool overwrite,
            Dictionary<string, NPCProfileSO> npcs,
            Dictionary<string, CaseFactSO> facts,
            Dictionary<string, EvidenceSO> evidence,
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
                d.triggerKeywords = new List<string> { "dealer", "money", "cash", "buy", "pay" };
                d.offerDescription = "The informant offers to sell the drug dealer's identity for cash.";
                d.initialPrice = 200;
                d.minimumPrice = 100;
                d.maximumPrice = 300;
                d.allowCounterOffer = true;
                d.triggerConditions = ConditionSet.Always();
                d.acceptanceConditions = ConditionSet.Always();
                d.fulfillmentConditions = ConditionSet.FromSingleGroup(new ConditionData { type = ConditionType.HasCurrency, threshold = 200 });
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
                d.triggerKeywords = new List<string> { "sentence", "reduction", "cooperate", "warehouse", "deal" };
                d.offerDescription = "Offer sentence reduction if the Dealer reveals the warehouse location after confronting him with E001.";
                ConditionSet e001Cond = ConditionSet.FromSingleGroup(new ConditionData { type = ConditionType.EvidencePresented, evidence = evidence["E001"], targetNPC = npcs["NPC_DEALER"] });
                d.triggerConditions = e001Cond;
                d.acceptanceConditions = e001Cond;
                d.fulfillmentConditions = e001Cond;
                d.authorizedFacts = new List<CaseFactSO> { facts["F002"] };
                d.rewards = new List<GameplayEffect> { new GameplayEffect { effectType = GameplayEffectType.UnlockLocation, targetId = "LOC_WAREHOUSE", description = "Unlock LOC_WAREHOUSE." } };
            });

            SetDeal("D003", d =>
            {
                d.SetDisplayTitleEditor("Warehouse Camera Access");
                d.dealTitle = "Warehouse Camera Access";
                d.targetNPC = npcs["NPC_GUARD"];
                d.initiative = NegotiationInitiative.Either;
                d.benefitType = DealBenefitType.Money;
                d.triggerKeywords = new List<string> { "camera", "money", "cash", "pay", "cctv" };
                d.offerDescription = "Pay the warehouse guard to unlock warehouse CCTV access.";
                d.initialPrice = 300;
                d.minimumPrice = 200;
                d.maximumPrice = 400;
                d.allowCounterOffer = true;
                ConditionSet guardCashCond = ConditionSet.FromSingleGroup(
                    new ConditionData { type = ConditionType.HasCurrency, threshold = 300 });
                d.triggerConditions = ConditionSet.Always();
                d.acceptanceConditions = guardCashCond;
                d.fulfillmentConditions = guardCashCond;
                d.authorizedFacts = new List<CaseFactSO> { facts["F003"], facts["F004"] };
                d.rewards = new List<GameplayEffect> { new GameplayEffect { effectType = GameplayEffectType.UnlockInteraction, targetId = "INT_WAREHOUSE_CAMERA", description = "Unlock warehouse CCTV extraction interaction." } };
            });

            SetDeal("D004", d =>
            {
                d.SetDisplayTitleEditor("Protect Accountant's Family");
                d.dealTitle = "Protect Accountant's Family";
                d.targetNPC = npcs["NPC_ACCOUNTANT"];
                d.initiative = NegotiationInitiative.PlayerInitiated;
                d.benefitType = DealBenefitType.FamilyProtection;
                d.triggerKeywords = new List<string> { "family", "protect", "protection", "safe" };
                d.offerDescription = "Grant witness protection for the Accountant's family.";
                ConditionSet accCond = ConditionSet.FromSingleGroup(
                    new ConditionData { type = ConditionType.HasAbility, requiredAbilityId = "ABILITY_WITNESS_PROTECTION" });
                d.triggerConditions = ConditionSet.Always();
                d.acceptanceConditions = accCond;
                d.fulfillmentConditions = accCond;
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
                d.triggerKeywords = new List<string> { "password", "affair", "reputation", "privacy" };
                d.offerDescription = "Keep the affair scandal private after presenting identified E004 in exchange for the safe password.";
                ConditionSet wifeCond = ConditionSet.FromSingleGroup(
                    new ConditionData { type = ConditionType.EvidenceAnalyzed, evidence = evidence["E004"], requiredStageId = "STAGE_IDENTIFIED" },
                    new ConditionData { type = ConditionType.EvidencePresented, evidence = evidence["E004"], targetNPC = npcs["NPC_WIFE"] });
                d.triggerConditions = wifeCond;
                d.acceptanceConditions = wifeCond;
                d.fulfillmentConditions = wifeCond;
                d.authorizedFacts = new List<CaseFactSO> { facts["F011"] };
                d.rewards = new List<GameplayEffect> { new GameplayEffect { effectType = GameplayEffectType.UnlockInteraction, targetId = "INT_OPEN_SAFE", description = "Unlock safe unlocking interaction." } };
            });

            SetDeal("D006", d =>
            {
                d.SetDisplayTitleEditor("Bodyguard Cooperation Deal");
                d.dealTitle = "Bodyguard Cooperation Deal";
                d.targetNPC = npcs["NPC_BODYGUARD"];
                d.initiative = NegotiationInitiative.PlayerInitiated;
                d.benefitType = DealBenefitType.CooperationAgreement;
                d.triggerKeywords = new List<string> { "transaction", "affair", "cooperate", "deal" };
                d.offerDescription = "Offer a cooperation agreement after presenting identified E004 to obtain the final transaction details.";
                ConditionSet bgCond = ConditionSet.FromSingleGroup(
                    new ConditionData { type = ConditionType.EvidenceAnalyzed, evidence = evidence["E004"], requiredStageId = "STAGE_IDENTIFIED" },
                    new ConditionData { type = ConditionType.EvidencePresented, evidence = evidence["E004"], targetNPC = npcs["NPC_BODYGUARD"] });
                d.triggerConditions = bgCond;
                d.acceptanceConditions = bgCond;
                d.fulfillmentConditions = bgCond;
                d.authorizedFacts = new List<CaseFactSO> { facts["F012"], facts["F013"] };
                d.rewards = new List<GameplayEffect> { new GameplayEffect { effectType = GameplayEffectType.AuthorizeFactDisclosure, targetAsset = facts["F012"], description = "Allow the Bodyguard to disclose the final transaction location and boss attendance." } };
            });
        }

        private static List<LocationData> BuildLocations(Dictionary<string, NPCProfileSO> npcs, Dictionary<string, EvidenceSO> evidence)
        {
            return new List<LocationData>
            {
                new LocationData { locationId = "LOC_STREET_INFORMANT", locationName = "Informant Street Corner", sceneReference = "Street_Informant", availableNPCs = new List<NPCProfileSO> { npcs["NPC_INFORMANT"] }, interactionIds = new List<string> { "INT_TALK_INFORMANT" } },
                new LocationData { locationId = "LOC_DEALER_HIDEOUT", locationName = "Dealer's Hideout", sceneReference = "Dealer_Hideout", availableNPCs = new List<NPCProfileSO> { npcs["NPC_DEALER"] }, collectibleEvidence = new List<EvidenceSO> { evidence["E001"] }, interactionIds = new List<string> { "INT_TALK_DEALER" } },
                new LocationData { locationId = "LOC_WAREHOUSE", locationName = "Staging Warehouse", sceneReference = "Warehouse", availableNPCs = new List<NPCProfileSO> { npcs["NPC_GUARD"] }, collectibleEvidence = new List<EvidenceSO> { evidence["E002"] }, interactionIds = new List<string> { "INT_TALK_GUARD", "INT_WAREHOUSE_CAMERA" } },
                new LocationData { locationId = "LOC_COMPANY_OFFICE", locationName = "Shell Company Office", sceneReference = "Company_Office", availableNPCs = new List<NPCProfileSO> { npcs["NPC_ACCOUNTANT"], npcs["NPC_WIFE"], npcs["NPC_BODYGUARD"] }, collectibleEvidence = new List<EvidenceSO> { evidence["E003"], evidence["E004"] }, interactionIds = new List<string> { "INT_SEARCH_OFFICE" } },
                new LocationData { locationId = "LOC_SAFE_ROOM", locationName = "Private Safe Room", sceneReference = "Office_SafeRoom", collectibleEvidence = new List<EvidenceSO> { evidence["E005"] }, interactionIds = new List<string> { "INT_OPEN_SAFE" } },
                new LocationData { locationId = "LOC_FINAL_MEETING", locationName = "Final Transaction Site", sceneReference = "Final_Transaction", collectibleEvidence = new List<EvidenceSO> { evidence["E006"] }, interactionIds = new List<string> { "INT_FINAL_BUST" } }
            };
        }

        private static List<ProgressionRuleData> BuildProgression(
            Dictionary<string, NPCProfileSO> npcs,
            Dictionary<string, CaseFactSO> facts,
            Dictionary<string, EvidenceSO> evidence)
        {
            return new List<ProgressionRuleData>
            {
                new ProgressionRuleData
                {
                    ruleId = "PROG_01_UNLOCK_DEALER", ruleTitle = "Unlock Dealer after F001", priority = 10,
                    conditions = ConditionSet.FromSingleGroup(new ConditionData { type = ConditionType.FactDiscovered, fact = facts["F001"] }),
                    effects = new List<GameplayEffect>
                    {
                        new GameplayEffect { effectType = GameplayEffectType.UnlockNPC, targetAsset = npcs["NPC_DEALER"] },
                        new GameplayEffect { effectType = GameplayEffectType.UnlockLocation, targetId = "LOC_DEALER_HIDEOUT" }
                    }
                },
                new ProgressionRuleData
                {
                    ruleId = "PROG_02_UNLOCK_WAREHOUSE", ruleTitle = "Unlock Warehouse & Guard after F002", priority = 20,
                    conditions = ConditionSet.FromSingleGroup(new ConditionData { type = ConditionType.FactDiscovered, fact = facts["F002"] }),
                    effects = new List<GameplayEffect>
                    {
                        new GameplayEffect { effectType = GameplayEffectType.UnlockLocation, targetId = "LOC_WAREHOUSE" },
                        new GameplayEffect { effectType = GameplayEffectType.UnlockNPC, targetAsset = npcs["NPC_GUARD"] }
                    }
                },
                new ProgressionRuleData
                {
                    ruleId = "PROG_03_UNLOCK_OFFICE", ruleTitle = "Unlock Office after F005 or F006", priority = 40,
                    conditions = new ConditionSet
                    {
                        anyOf = new List<ConditionGroup>
                        {
                            new ConditionGroup { allOf = new List<ConditionData> { new ConditionData { type = ConditionType.FactDiscovered, fact = facts["F005"] } } },
                            new ConditionGroup { allOf = new List<ConditionData> { new ConditionData { type = ConditionType.FactDiscovered, fact = facts["F006"] } } }
                        }
                    },
                    effects = new List<GameplayEffect> { new GameplayEffect { effectType = GameplayEffectType.UnlockLocation, targetId = "LOC_COMPANY_OFFICE" } }
                },
                new ProgressionRuleData
                {
                    ruleId = "PROG_04_UNLOCK_ACCOUNTANT", ruleTitle = "Unlock Accountant after E003", priority = 50,
                    conditions = ConditionSet.FromSingleGroup(new ConditionData { type = ConditionType.HasEvidence, evidence = evidence["E003"] }),
                    effects = new List<GameplayEffect> { new GameplayEffect { effectType = GameplayEffectType.UnlockNPC, targetAsset = npcs["NPC_ACCOUNTANT"] } }
                },
                new ProgressionRuleData
                {
                    ruleId = "PROG_05_UNLOCK_WIFE_BODYGUARD", ruleTitle = "Unlock Wife & Bodyguard after F009/F010", priority = 60,
                    conditions = new ConditionSet
                    {
                        anyOf = new List<ConditionGroup>
                        {
                            new ConditionGroup { allOf = new List<ConditionData> { new ConditionData { type = ConditionType.FactDiscovered, fact = facts["F009"] } } },
                            new ConditionGroup { allOf = new List<ConditionData> { new ConditionData { type = ConditionType.FactDiscovered, fact = facts["F010"] } } }
                        }
                    },
                    effects = new List<GameplayEffect>
                    {
                        new GameplayEffect { effectType = GameplayEffectType.UnlockNPC, targetAsset = npcs["NPC_WIFE"] },
                        new GameplayEffect { effectType = GameplayEffectType.UnlockNPC, targetAsset = npcs["NPC_BODYGUARD"] }
                    }
                },
                new ProgressionRuleData
                {
                    ruleId = "PROG_06_UNLOCK_SAFE", ruleTitle = "Unlock Safe Room after F011", priority = 70,
                    conditions = ConditionSet.FromSingleGroup(new ConditionData { type = ConditionType.FactDiscovered, fact = facts["F011"] }),
                    effects = new List<GameplayEffect> { new GameplayEffect { effectType = GameplayEffectType.UnlockLocation, targetId = "LOC_SAFE_ROOM" } }
                },
                new ProgressionRuleData
                {
                    ruleId = "PROG_07_UNLOCK_FINAL_EVENT", ruleTitle = "Unlock Final Transaction after F012 & F013", priority = 80,
                    conditions = ConditionSet.FromSingleGroup(
                        new ConditionData { type = ConditionType.FactDiscovered, fact = facts["F012"] },
                        new ConditionData { type = ConditionType.FactDiscovered, fact = facts["F013"] }),
                    effects = new List<GameplayEffect> { new GameplayEffect { effectType = GameplayEffectType.UnlockLocation, targetId = "LOC_FINAL_MEETING" } }
                }
            };
        }

        private static List<ObjectiveData> BuildObjectives(Dictionary<string, CaseFactSO> facts, Dictionary<string, EvidenceSO> evidence)
        {
            return new List<ObjectiveData>
            {
                new ObjectiveData { objectiveId = "OBJ_01_DEALER", objectiveTitle = "Identify the street dealer", completionConditions = ConditionSet.FromSingleGroup(new ConditionData { type = ConditionType.FactDiscovered, fact = facts["F001"] }) },
                new ObjectiveData { objectiveId = "OBJ_02_WAREHOUSE", objectiveTitle = "Locate the staging warehouse", prerequisiteObjectiveIds = new List<string> { "OBJ_01_DEALER" }, completionConditions = ConditionSet.FromSingleGroup(new ConditionData { type = ConditionType.FactDiscovered, fact = facts["F002"] }) },
                new ObjectiveData { objectiveId = "OBJ_03_CCTV", objectiveTitle = "Recover warehouse CCTV footage", prerequisiteObjectiveIds = new List<string> { "OBJ_02_WAREHOUSE" }, completionConditions = ConditionSet.FromSingleGroup(new ConditionData { type = ConditionType.HasEvidence, evidence = evidence["E002"] }) },
                new ObjectiveData { objectiveId = "OBJ_04_OFFICE", objectiveTitle = "Trace the shell company office", prerequisiteObjectiveIds = new List<string> { "OBJ_03_CCTV" }, completionConditions = ConditionSet.FromSingleGroup(new ConditionData { type = ConditionType.FactDiscovered, fact = facts["F006"] }) },
                new ObjectiveData { objectiveId = "OBJ_05_FINANCIAL", objectiveTitle = "Seize money laundering records", isOptional = true, prerequisiteObjectiveIds = new List<string> { "OBJ_04_OFFICE" }, completionConditions = ConditionSet.FromSingleGroup(new ConditionData { type = ConditionType.HasEvidence, evidence = evidence["E005"] }) },
                new ObjectiveData { objectiveId = "OBJ_06_FINAL_BUST", objectiveTitle = "Arrest the boss red-handed at the transaction", prerequisiteObjectiveIds = new List<string> { "OBJ_04_OFFICE" }, completionConditions = ConditionSet.FromSingleGroup(new ConditionData { type = ConditionType.HasEvidence, evidence = evidence["E006"] }) }
            };
        }

        private static List<EndingData> BuildEndings(Dictionary<string, EvidenceSO> evidence)
        {
            return new List<EndingData>
            {
                new EndingData
                {
                    endingId = "ENDING_COMPLETE_INVESTIGATION",
                    endingTitle = "Complete Investigation",
                    endingCategory = EndingCategory.CompleteInvestigation,
                    priority = 100,
                    description = "Arrest the boss red-handed (E006) and seize full money laundering records (E005).",
                    endingConditions = ConditionSet.FromSingleGroup(
                        new ConditionData { type = ConditionType.HasEvidence, evidence = evidence["E006"] },
                        new ConditionData { type = ConditionType.HasEvidence, evidence = evidence["E005"] })
                },
                new EndingData
                {
                    endingId = "ENDING_PARTIAL_SUCCESS",
                    endingTitle = "Partial Success",
                    endingCategory = EndingCategory.PartialSuccess,
                    priority = 60,
                    description = "Arrest the boss red-handed (E006) without seizing the money laundering records (E005).",
                    endingConditions = ConditionSet.FromSingleGroup(
                        new ConditionData { type = ConditionType.HasEvidence, evidence = evidence["E006"] },
                        new ConditionData { type = ConditionType.HasEvidence, evidence = evidence["E005"], negate = true })
                },
                new EndingData
                {
                    endingId = "ENDING_FINANCIAL_EVIDENCE_ONLY",
                    endingTitle = "Financial Evidence Only",
                    endingCategory = EndingCategory.FinancialEvidenceOnly,
                    priority = 40,
                    description = "Seize the money laundering ledgers (E005) without catching the boss at the transaction (E006).",
                    endingConditions = ConditionSet.FromSingleGroup(
                        new ConditionData { type = ConditionType.HasEvidence, evidence = evidence["E005"] },
                        new ConditionData { type = ConditionType.HasEvidence, evidence = evidence["E006"], negate = true })
                },
                new EndingData
                {
                    endingId = "ENDING_INSUFFICIENT_EVIDENCE",
                    endingTitle = "Insufficient Evidence",
                    endingCategory = EndingCategory.InsufficientEvidence,
                    priority = 10,
                    description = "Key evidence has not yet been gathered to convict.",
                    endingConditions = ConditionSet.Always()
                }
            };
        }
    }
}
