using System.Collections.Generic;

namespace PoliceSimulation.Interrogation
{
    /// <summary>
    /// Builds the canonical Warehouse Case (Section 19) for demo assets and automated tests.
    /// </summary>
    public static class WarehouseCaseFactory
    {
        public static CaseData CreateWarehouseCase()
        {
            var c = new CaseData
            {
                caseDefinitionId = "warehouse_case_01",
                title = "Vụ án nhà kho",
                contentVersion = 1
            };

            c.topics.AddRange(new[]
            {
                new TopicData
                {
                    topicId = "camera_shutdown",
                    displayName = "Camera nhà kho",
                    publicDescription = "Hệ thống camera giám sát tại nhà kho đêm xảy ra vụ việc.",
                    aliases = new List<string> { "camera", "cam", "ghi hình", "máy quay", "tắt camera", "log" },
                    isPublic = true
                },
                new TopicData
                {
                    topicId = "who_ordered_camera",
                    displayName = "Người ra lệnh tắt camera",
                    publicDescription = "Ai là người yêu cầu hoặc ra lệnh tắt camera.",
                    aliases = new List<string> { "ai ra lệnh", "ai bảo", "chủ mưu", "quản lý", "lan", "người đứng sau" },
                    isPublic = true
                },
                new TopicData
                {
                    topicId = "truck_departure",
                    displayName = "Xe tải rời kho",
                    publicDescription = "Chiếc xe tải rời khỏi nhà kho lúc 22:15.",
                    aliases = new List<string> { "xe tải", "xe", "22:15", "cổng", "tài xế", "lái xe" },
                    isPublic = true
                },
                new TopicData
                {
                    topicId = "side_door",
                    displayName = "Cửa phụ nhà kho",
                    publicDescription = "Cửa phụ phía sau kho và việc vận chuyển hàng.",
                    aliases = new List<string> { "cửa phụ", "cửa sau", "kiện hàng", "vận chuyển", "vị trí gác" },
                    isPublic = true
                },
                new TopicData
                {
                    topicId = "family_safety",
                    displayName = "An toàn gia đình",
                    publicDescription = "Sự an toàn của người thân nhân chứng.",
                    aliases = new List<string> { "gia đình", "người thân", "bảo vệ", "vợ con", "an toàn", "trả thù" },
                    isPublic = true
                },
                new TopicData
                {
                    topicId = "final_destination",
                    displayName = "Địa điểm giao hàng cuối",
                    publicDescription = "Nơi lô hàng được chuyển đến sau cùng.",
                    aliases = new List<string> { "địa điểm", "giao hàng", "bến", "đích đến", "chở đi đâu" },
                    isPublic = true
                }
            });

            c.facts.AddRange(new[]
            {
                new FactData { factId = "F001", truthText = "Minh làm ca đêm ở kho.", knownByNpcIds = { "npc_minh_01", "npc_hung_01" }, topicIds = { "camera_shutdown" } },
                new FactData { factId = "F002", truthText = "Camera bị tắt thủ công.", knownByNpcIds = { "npc_minh_01" }, topicIds = { "camera_shutdown" }, claimIds = { "C002_TRUE" } },
                new FactData { factId = "F003", truthText = "Quản lý Lan ra lệnh tắt camera.", knownByNpcIds = { "npc_minh_01" }, topicIds = { "camera_shutdown", "who_ordered_camera" }, claimIds = { "C003_COVER", "C003_HINT", "C003_TRUE" } },
                new FactData { factId = "F004", truthText = "Xe tải rời kho lúc 22:15.", knownByNpcIds = { "npc_minh_01", "npc_hung_01" }, topicIds = { "truck_departure" }, claimIds = { "C004_TRUE" } },
                new FactData { factId = "F005", truthText = "Hùng thấy người lái mặc áo xanh.", knownByNpcIds = { "npc_hung_01" }, topicIds = { "truck_departure" }, claimIds = { "C005_TRUE" } },
                new FactData { factId = "F006", truthText = "Minh lo gia đình bị trả thù.", knownByNpcIds = { "npc_minh_01" }, topicIds = { "family_safety" } },
                new FactData { factId = "F007", truthText = "Có cửa phụ phía sau kho.", knownByNpcIds = { "npc_minh_01", "npc_hung_01" }, topicIds = { "side_door" } },
                new FactData { factId = "F008", truthText = "Hùng rời vị trí trước khi xe đi.", knownByNpcIds = { "npc_hung_01" }, topicIds = { "side_door" }, claimIds = { "C008_COVER", "C008_TRUE" } },
                new FactData { factId = "F009", truthText = "Một kiện hàng bị chuyển qua cửa phụ.", knownByNpcIds = { "npc_hung_01" }, topicIds = { "side_door" }, claimIds = { "C009_TRUE" } },
                new FactData { factId = "F010", truthText = "Địa điểm giao cuối cùng là bến đông.", knownByNpcIds = new List<string>(), topicIds = { "final_destination" } }
            });

            c.evidences.AddRange(new[]
            {
                new EvidenceData
                {
                    evidenceId = "E001",
                    displayName = "Log hệ thống camera",
                    publicDescription = "Bản ghi hệ thống cho thấy camera bị tắt thủ công.",
                    relatedTopicIds = { "camera_shutdown" },
                    contradictsClaimIds = { "C003_COVER" },
                    supportsClaimIds = { "C002_TRUE" },
                    aliases = { "log", "bản ghi", "e001", "camera" }
                },
                new EvidenceData
                {
                    evidenceId = "E002",
                    displayName = "Ảnh xe tải ở cổng",
                    publicDescription = "Ảnh chụp chiếc xe tải rời cổng kho lúc 22:15.",
                    relatedTopicIds = { "truck_departure" },
                    supportsClaimIds = { "C004_TRUE" },
                    aliases = { "ảnh", "xe tải", "e002", "22:15" }
                },
                new EvidenceData
                {
                    evidenceId = "E003",
                    displayName = "Dấu vận chuyển cửa phụ",
                    publicDescription = "Vết kéo kiện hàng tại cửa phụ phía sau kho.",
                    relatedTopicIds = { "side_door" },
                    contradictsClaimIds = { "C008_COVER" },
                    supportsClaimIds = { "C009_TRUE" },
                    aliases = { "dấu", "cửa phụ", "e003", "kiện hàng" }
                }
            });

            c.deals.Add(new DealData
            {
                dealDefinitionId = "D_PROTECT_FAMILY",
                displayName = "Bảo vệ gia đình nhân chứng",
                publicDescription = "Đưa gia đình nhân chứng đến nơi an toàn.",
                scope = DealScope.Team,
                minTrustToAccept = 40,
                requiredCapability = "witness_protection",
                fulfillmentEvent = "FamilyProtectionActivated",
                fulfillmentTrustDelta = 20,
                fulfillmentFearDelta = -10,
                fulfillmentAngerDelta = -5,
                eligibleClaimIdsOnFulfilled = { "C003_TRUE" },
                unlockOnAccepted = false,
                repeatRewardAllowed = false,
                aliases = { "bảo vệ gia đình", "bảo vệ", "gia đình", "an toàn" }
            });

            // Claims
            c.claims.AddRange(new[]
            {
                new ClaimData
                {
                    claimId = "C003_COVER",
                    relatedFactId = "F003",
                    assertionKind = AssertionKind.DeliberateLie,
                    canonicalText = "Camera bị lỗi kỹ thuật.",
                    topicId = "camera_shutdown",
                    disclosureLevel = DisclosureLevel.Full,
                    isProgressionCritical = false,
                    isPublic = true,
                    authoredVariants =
                    {
                        new ClaimVariantData { variantId = "V003_C1", text = "Camera hôm đó bị lỗi kỹ thuật nên tự ngắt, tôi không biết gì thêm.", emotion = NpcEmotion.guarded, animation = NpcAnimation.look_away },
                        new ClaimVariantData { variantId = "V003_C2", text = "Hệ thống cũ rồi, nó trục trặc suốt, chắc bị lỗi kỹ thuật thôi.", emotion = NpcEmotion.guarded, animation = NpcAnimation.none }
                    }
                },
                new ClaimData
                {
                    claimId = "C003_HINT",
                    relatedFactId = "F003",
                    assertionKind = AssertionKind.Truthful,
                    canonicalText = "Tôi đã không nói hết sự thật về camera.",
                    topicId = "camera_shutdown",
                    disclosureLevel = DisclosureLevel.Hint,
                    isProgressionCritical = true,
                    anyOf =
                    {
                        new ConditionGroupData
                        {
                            allOf =
                            {
                                new ConditionPredicateData { kind = ConditionKind.EvidencePresented, targetId = "E001" },
                                new ConditionPredicateData { kind = ConditionKind.ContradictionVerified, targetId = "C003_COVER" }
                            }
                        }
                    },
                    authoredVariants =
                    {
                        new ClaimVariantData { variantId = "V003_H1", text = "Được rồi... Tôi đã không nói hết. Đúng là camera không tự hỏng, nhưng tôi chưa thể nói tên người đó.", emotion = NpcEmotion.nervous, animation = NpcAnimation.look_away },
                        new ClaimVariantData { variantId = "V003_H2", text = "Anh có bản ghi rồi thì tôi không chối nữa. Có người bảo tôi làm vậy, nhưng tôi còn gia đình.", emotion = NpcEmotion.nervous, animation = NpcAnimation.none }
                    }
                },
                new ClaimData
                {
                    claimId = "C003_TRUE",
                    relatedFactId = "F003",
                    assertionKind = AssertionKind.Truthful,
                    canonicalText = "Lan đã yêu cầu tôi tắt camera.",
                    topicId = "who_ordered_camera",
                    disclosureLevel = DisclosureLevel.Full,
                    isProgressionCritical = true,
                    retractsClaimIds = { "C003_COVER" },
                    anyOf =
                    {
                        new ConditionGroupData
                        {
                            allOf =
                            {
                                new ConditionPredicateData { kind = ConditionKind.MinTrust, value = 75 },
                                new ConditionPredicateData { kind = ConditionKind.EvidencePresented, targetId = "E001" }
                            }
                        },
                        new ConditionGroupData
                        {
                            allOf =
                            {
                                new ConditionPredicateData { kind = ConditionKind.DealState, targetId = "D_PROTECT_FAMILY", expectedDealState = DealStatus.Fulfilled },
                                new ConditionPredicateData { kind = ConditionKind.MinTrust, value = 60 }
                            }
                        }
                    },
                    authoredVariants =
                    {
                        new ClaimVariantData { variantId = "V003_A", text = "Lan đã yêu cầu tôi tắt camera.", emotion = NpcEmotion.nervous, animation = NpcAnimation.nod },
                        new ClaimVariantData { variantId = "V003_B", text = "Được rồi... Quản lý Lan bảo tôi tắt camera đêm đó.", emotion = NpcEmotion.nervous, animation = NpcAnimation.look_away }
                    }
                },
                new ClaimData
                {
                    claimId = "C008_COVER",
                    relatedFactId = "F008",
                    assertionKind = AssertionKind.DeliberateLie,
                    canonicalText = "Tôi ở vị trí gác suốt ca.",
                    topicId = "side_door",
                    disclosureLevel = DisclosureLevel.Full,
                    isPublic = true,
                    authoredVariants =
                    {
                        new ClaimVariantData { variantId = "V008_C1", text = "Tôi đứng gác ở cổng suốt ca, chẳng đi đâu cả.", emotion = NpcEmotion.guarded, animation = NpcAnimation.none }
                    }
                },
                new ClaimData
                {
                    claimId = "C008_TRUE",
                    relatedFactId = "F008",
                    assertionKind = AssertionKind.Truthful,
                    canonicalText = "Tôi có rời vị trí gác trước khi xe tải đi.",
                    topicId = "side_door",
                    disclosureLevel = DisclosureLevel.Full,
                    isProgressionCritical = true,
                    retractsClaimIds = { "C008_COVER" },
                    anyOf =
                    {
                        new ConditionGroupData
                        {
                            allOf =
                            {
                                new ConditionPredicateData { kind = ConditionKind.EvidencePresented, targetId = "E003" },
                                new ConditionPredicateData { kind = ConditionKind.ContradictionVerified, targetId = "C008_COVER" }
                            }
                        }
                    },
                    authoredVariants =
                    {
                        new ClaimVariantData { variantId = "V008_A", text = "Thôi được, tôi có rời vị trí gác một lát trước khi xe tải rời kho.", emotion = NpcEmotion.angry, animation = NpcAnimation.look_away }
                    }
                },
                new ClaimData
                {
                    claimId = "C005_TRUE",
                    relatedFactId = "F005",
                    assertionKind = AssertionKind.Truthful,
                    canonicalText = "Người lái xe tải mặc áo xanh.",
                    topicId = "truck_departure",
                    disclosureLevel = DisclosureLevel.Full,
                    isProgressionCritical = true,
                    anyOf =
                    {
                        new ConditionGroupData
                        {
                            allOf =
                            {
                                new ConditionPredicateData { kind = ConditionKind.EvidencePresented, targetId = "E002" }
                            }
                        }
                    },
                    authoredVariants =
                    {
                        new ClaimVariantData { variantId = "V005_A", text = "Nếu anh có ảnh xe ở cổng rồi thì tôi nói luôn: người lái xe mặc áo xanh.", emotion = NpcEmotion.guarded, animation = NpcAnimation.nod }
                    }
                }
            });

            // Profiles
            c.npcProfiles.Add(new NpcProfileData
            {
                npcDefinitionId = "npc_minh_01",
                displayName = "Minh",
                pronounSelf = "tôi",
                pronounOther = "anh",
                initialToughness = 65,
                initialFear = 25,
                initialTrust = 45,
                initialAnger = 10,
                traits = { NpcTrait.FamilyProtective, NpcTrait.Distrustful },
                internalMotivation = "Bảo vệ an toàn cho gia đình khỏi bị trả thù.",
                publicRoleDescription = "Nhân viên trực ca đêm tại nhà kho.",
                speechStyleDescription = "Nói ngắn gọn, dè dặt, cảnh giác.",
                knownFactIds = { "F001", "F002", "F003", "F004", "F006", "F007" },
                knownClaimIds = { "C003_COVER", "C003_HINT", "C003_TRUE" },
                availableDealIds = { "D_PROTECT_FAMILY" },
                defaultCasePolicy = OutputPolicy.Authored
            });

            c.npcProfiles.Add(new NpcProfileData
            {
                npcDefinitionId = "npc_hung_01",
                displayName = "Hùng",
                pronounSelf = "tôi",
                pronounOther = "anh",
                initialToughness = 80,
                initialFear = 15,
                initialTrust = 20,
                initialAnger = 15,
                traits = { NpcTrait.Defiant },
                internalMotivation = "Giấu việc rời vị trí gác đêm xảy ra sự cố.",
                publicRoleDescription = "Bảo vệ cổng nhà kho.",
                speechStyleDescription = "Cứng đầu, hay phản ứng gắt khi bị dồn ép.",
                knownFactIds = { "F001", "F004", "F005", "F007", "F008", "F009" },
                knownClaimIds = { "C008_COVER", "C008_TRUE", "C005_TRUE" },
                availableDealIds = new List<string>(),
                defaultCasePolicy = OutputPolicy.Authored
            });

            return c;
        }
    }
}
