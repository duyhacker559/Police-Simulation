using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

/// <summary>
/// Inspector cho Item. Dùng SerializedObject/SerializedProperty nên có Undo/Redo, prefab override
/// và tự đánh dấu dirty (không cần SetDirty). Trạng thái đóng/mở các mục được nhớ trong phiên làm việc.
/// </summary>
[CustomEditor(typeof(Item))]
public class ItemEditor : Editor
{
    private const string StatePrefix = "ItemEditor.";

    // ReorderableList của các danh sách Modify (consumeEffect + effects[i].effects), key theo propertyPath
    private readonly Dictionary<string, ReorderableList> _modifyLists = new Dictionary<string, ReorderableList>();

    // Kiểm tra trùng Item ID với các Item khác trong project (Game tìm item theo itemID)
    private string _idCheckedFor;
    private readonly List<string> _duplicateIdAssets = new List<string>();

    // ── Model thuần icon: prefab chỉ có SpriteRenderer + ItemIconModel, sprite lấy từ Item.icon lúc chạy ──
    private void DrawIconModelHelper()
    {
        GameObject model = P("model").objectReferenceValue as GameObject;
        bool iconModel = model != null && model.GetComponentInChildren<ItemIconModel>(true) != null;

        if (iconModel)
        {
            if (P("icon").objectReferenceValue == null)
                EditorGUILayout.HelpBox("Model này lấy sprite từ Icon của item, nhưng Icon đang trống — item sẽ không hiển thị.", MessageType.Warning);
            else
                EditorGUILayout.HelpBox("Model thuần icon: sprite lấy từ Icon của item (kích thước chỉnh ở Fit Size trên prefab).", MessageType.None);
        }

        if (GUILayout.Button(new GUIContent("Dùng Model thuần Icon", "Tạo (nếu chưa có) prefab ItemIconModel rồi gán vào ô Model")))
            AssignIconModel();
    }

    private void AssignIconModel()
    {
        GameObject prefab = null;
        foreach (string guid in AssetDatabase.FindAssets("ItemIconModel t:Prefab"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (System.IO.Path.GetFileNameWithoutExtension(path) != "ItemIconModel") continue;
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab != null && prefab.GetComponent<ItemIconModel>() != null) break;
            prefab = null;
        }

        if (prefab == null)
        {
            string dir = System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(target));
            if (string.IsNullOrEmpty(dir)) dir = "Assets";
            string path = AssetDatabase.GenerateUniqueAssetPath(dir.Replace('\\', '/') + "/ItemIconModel.prefab");

            GameObject go = new GameObject("ItemIconModel", typeof(SpriteRenderer), typeof(ItemIconModel));
            prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            DestroyImmediate(go);
            Debug.Log($"[ItemEditor] Đã tạo prefab model thuần icon: {path}", prefab);
        }

        SerializedProperty model = P("model");
        if (model.objectReferenceValue != null && model.objectReferenceValue != prefab &&
            !EditorUtility.DisplayDialog("Thay Model?", $"Item đã có Model '{model.objectReferenceValue.name}'. Thay bằng model thuần icon?", "Thay", "Giữ nguyên"))
            return;

        model.objectReferenceValue = prefab;
    }

    private SerializedProperty P(string name)
    {
        return serializedObject.FindProperty(name);
    }

    private void OnEnable()
    {
        _modifyLists.Clear();
        _idCheckedFor = null;
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        RefreshDuplicateIdsIfNeeded();

        DrawTopBar();
        DrawWarnings();

        DrawBasicInfo();
        DrawVisuals();

        if ((ItemType)P("_itemType").enumValueIndex == ItemType.Armor)
            DrawArmor();
        else
            DrawHeldBonuses();

        DrawStats();
        DrawPassive();
        DrawConsumable();
        DrawUsable();
        DrawUseSound();
        DrawAttack();

        serializedObject.ApplyModifiedProperties();
    }

    // ------------------------------------------------------------------ helpers

    private void F(string propertyName, string label = null, string tooltip = null)
    {
        SerializedProperty p = P(propertyName);
        if (p == null)
        {
            EditorGUILayout.HelpBox("Không tìm thấy field '" + propertyName + "' trong Item.", MessageType.Error);
            return;
        }

        if (label == null) EditorGUILayout.PropertyField(p, true);
        else EditorGUILayout.PropertyField(p, new GUIContent(label, tooltip), true);
    }

    private static void Section(string key, string title, Action body, bool defaultOpen = true)
    {
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            if (Foldout(key, title, defaultOpen))
            {
                EditorGUI.indentLevel++;
                body();
                EditorGUI.indentLevel--;
            }
        }
    }

    private static void SubSection(string key, string title, Action body, bool defaultOpen = true)
    {
        if (!Foldout(key, title, defaultOpen)) return;
        EditorGUI.indentLevel++;
        body();
        EditorGUI.indentLevel--;
    }

    private static bool Foldout(string key, string title, bool defaultOpen)
    {
        string stateKey = StatePrefix + key;
        bool open = SessionState.GetBool(stateKey, defaultOpen);
        bool now = EditorGUILayout.Foldout(open, title, true);
        if (now != open) SessionState.SetBool(stateKey, now);
        return now;
    }

    // ------------------------------------------------------------------ top bar + warnings

    private void DrawTopBar()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
        {
            Rect iconRect = GUILayoutUtility.GetRect(48f, 48f, GUILayout.Width(48f), GUILayout.Height(48f));
            Sprite sprite = P("icon").objectReferenceValue as Sprite;
            if (sprite != null && sprite.texture != null)
            {
                Texture2D tex = sprite.texture;
                Rect tr = sprite.textureRect;
                GUI.DrawTextureWithTexCoords(iconRect, tex,
                    new Rect(tr.x / tex.width, tr.y / tex.height, tr.width / tex.width, tr.height / tex.height));
            }
            else
            {
                EditorGUI.DrawRect(iconRect, new Color(0f, 0f, 0f, 0.15f));
            }

            using (new EditorGUILayout.VerticalScope())
            {
                string itemName = P("itemName").stringValue;
                EditorGUILayout.LabelField(string.IsNullOrEmpty(itemName) ? "(chưa đặt tên)" : itemName, EditorStyles.boldLabel);

                string typeName = P("_itemType").enumDisplayNames[P("_itemType").enumValueIndex];
                string id = P("itemID").stringValue;
                EditorGUILayout.LabelField(typeName + "  •  ID: " + (string.IsNullOrEmpty(id) ? "-" : id), EditorStyles.miniLabel);
            }
        }
    }

    private void RefreshDuplicateIdsIfNeeded()
    {
        string current = P("itemID").stringValue;
        if (current == _idCheckedFor || EditorGUIUtility.editingTextField) return;

        _idCheckedFor = current;
        _duplicateIdAssets.Clear();
        if (string.IsNullOrEmpty(current)) return;

        foreach (string guid in AssetDatabase.FindAssets("t:Item"))
        {
            Item other = AssetDatabase.LoadAssetAtPath<Item>(AssetDatabase.GUIDToAssetPath(guid));
            if (other != null && other != target && other.itemID == current)
                _duplicateIdAssets.Add(other.name);
        }
    }

    private void DrawWarnings()
    {
        ItemType type = (ItemType)P("_itemType").enumValueIndex;
        bool isWeapon = P("isWeapon").boolValue;

        if (string.IsNullOrWhiteSpace(P("itemName").stringValue))
            Warn("Item Name đang trống.");

        if (string.IsNullOrWhiteSpace(P("itemID").stringValue))
            Warn("Item ID đang trống — game tìm item theo ID nên item này sẽ không được tìm thấy.");
        else if (_duplicateIdAssets.Count > 0)
            Warn("Item ID bị trùng với: " + string.Join(", ", _duplicateIdAssets) + ".");

        if (P("icon").objectReferenceValue == null)
            Warn("Chưa có Icon.");

        if (P("model").objectReferenceValue == null && P("model_R").objectReferenceValue == null)
            Warn("Chưa có Model — item rơi ngoài thế giới / cầm trên tay sẽ không hiển thị.");

        if (type == ItemType.Weapon && !isWeapon)
        {
            if (WarnWithFix("Item Type là Weapon nhưng ô 'Weapon' chưa bật.", "Bật Weapon"))
                P("isWeapon").boolValue = true;
        }
        else if (type != ItemType.Weapon && isWeapon)
        {
            if (WarnWithFix("Ô 'Weapon' đang bật nhưng Item Type không phải Weapon.", "Tắt Weapon"))
                P("isWeapon").boolValue = false;
        }

        if (isWeapon && P("isConsumable").boolValue)
            Warn("Item vừa là Weapon vừa là Consumable — nó sẽ được xử lý như vật phẩm cộng dồn (stack), độ bền không còn là độ bền.");

        if (type == ItemType.Armor)
        {
            bool hasVisual = P("armor_modelType").enumValueIndex == (int)ArmorModelType.Texture
                ? P("armor_Sprite").objectReferenceValue != null
                : P("armor_Model").objectReferenceValue != null;
            if (!hasVisual) Warn("Armor chưa có Sprite / Model hiển thị khi mặc.");
        }

        if (P("isConsumable").boolValue && P("consumeEffect").arraySize == 0)
            Warn("Consumable chưa có Effect nào.");

        if (P("canAttack").boolValue)
        {
            if (P("canShoot").boolValue)
            {
                if (P("projectile").objectReferenceValue == null) Warn("Can Shoot bật nhưng chưa có Projectile.");
                if (P("clipSize").intValue <= 0) Warn("Can Shoot bật nhưng Clip Size <= 0 — vũ khí sẽ không bắn được.");
                if (P("durability").intValue <= 0) Warn("Durability <= 0 — vũ khí sinh ra đã hết đạn / hỏng.");
            }

            if (P("canMelee").boolValue && P("hitbox").objectReferenceValue == null)
                Warn("Can Melee bật nhưng chưa có Hitbox.");
        }
    }

    private static void Warn(string message)
    {
        EditorGUILayout.HelpBox(message, MessageType.Warning);
    }

    private static bool WarnWithFix(string message, string buttonLabel)
    {
        bool clicked = false;
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.HelpBox(message, MessageType.Warning);
            if (GUILayout.Button(buttonLabel, GUILayout.Width(90f), GUILayout.Height(38f)))
                clicked = true;
        }
        return clicked;
    }

    // ------------------------------------------------------------------ sections

    private void DrawBasicInfo()
    {
        Section("basic", "Basic Info", () =>
        {
            F("itemName", "Item Name");
            F("itemID", "Item ID", "Dùng để tìm item (Game.GetItemDataFromName). Phải duy nhất.");

            SerializedProperty typeProp = P("_itemType");
            EditorGUILayout.PropertyField(typeProp, new GUIContent("Item Type"));
            // Giữ chuỗi itemType đồng bộ với enum như bản editor cũ
            P("itemType").stringValue = typeProp.enumNames[typeProp.enumValueIndex];

            EditorGUILayout.Space();
            SerializedProperty desc = P("itemDescription");
            EditorGUILayout.LabelField("Item Description");
            desc.stringValue = EditorGUILayout.TextArea(desc.stringValue, GUILayout.MinHeight(40f));

            EditorGUILayout.Space();
            F("isWeapon", "Weapon", "Item là vũ khí: không stack, amount = độ bền.");
            F("inputKey", "Pick Up Key");
        });
    }

    private void DrawVisuals()
    {
        Section("visuals", "Visuals", () =>
        {
            F("icon", "Icon");
            EditorGUILayout.Space();

            F("model", "Model", "Model rơi ngoài thế giới (và model tay phải nếu Held Model R trống).");
            F("model_R", "Held Model R (ItemR)", "Trống = dùng Model.");
            F("model_L", "Held Model L (ItemL)", "Trống = tay trái không hiển thị gì.");
            DrawIconModelHelper();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("World Model Offset (dịch model trên ItemObject)", EditorStyles.boldLabel);
            F("worldModelOffset", "Offset", "Cộng vào localPosition của Model khi render trên ItemObject. Dùng cho item Building (hoặc prefab có pivot lệch tâm).");

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Hand Offset (khi cầm trên tay)", EditorStyles.boldLabel);
            F("handOffset_X", "Offset X");
            F("handOffset_Y", "Offset Y");

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Held Model Offset (dịch model trong tay)", EditorStyles.boldLabel);
            F("heldModelOffset", "Offset R", "Cộng vào localPosition model tay phải. Dùng khi root/handle của prefab ở (0,0,0).");
            F("heldModelOffset_L", "Offset L");

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Hand Animations", EditorStyles.boldLabel);
            F("holdAnimation", "Holding (loop)");
            F("attackAnimation", "Attack (trigger)");
            F("reloadAnimation", "Reload (trigger)");
            F("equipAnimation", "Equip (trigger)");
        });
    }

    private void DrawArmor()
    {
        Section("armor", "Wearable Stats", () =>
        {
            SerializedProperty modelType = P("armor_modelType");
            EditorGUILayout.PropertyField(modelType, new GUIContent("Model Type"));
            if (modelType.enumValueIndex == (int)ArmorModelType.Texture)
                F("armor_Sprite", "Sprite");
            else
                F("armor_Model", "Model");

            EditorGUILayout.Space();

            SerializedProperty armorType = P("armorType");
            EditorGUILayout.PropertyField(armorType, new GUIContent("Slot"));
            // Head = 0, Body = 1, Pant = 2 (trùng thứ tự enum ArmorType)
            P("wearSlot").intValue = armorType.enumValueIndex;
            if (armorType.enumValueIndex == (int)ArmorType.Head)
                F("hide_Hair", "Hide Hair");

            EditorGUILayout.Space();
            F("armor", "Armor");
            F("armor_regen", "Regen");
            F("defense", "Defense");

            EditorGUILayout.Space();
            F("range", "Range");
            F("speed", "Speed");
        });
    }

    private void DrawHeldBonuses()
    {
        // Item cầm trên tay (vũ khí) có thể tăng giáp / tầm / tốc.
        Section("heldBonuses", "Held Bonuses (khi cầm trên tay)", () =>
        {
            F("armor", "Armor");
            F("armor_regen", "Armor Regen");
            F("defense", "Defense");
            EditorGUILayout.Space();
            F("range", "Range");
            F("speed", "Speed");
        });
    }

    private void DrawStats()
    {
        Section("stats", "Stats", () =>
        {
            F("canSell", "Can Sell");
            using (new EditorGUI.DisabledScope(!P("canSell").boolValue))
                F("value", "Value");
            F("amountThreshold", "Amount Threshold");
            EditorGUILayout.Space();

            F("weight", "Weight");
            EditorGUILayout.Space();

            F("haveLifeTime", "Have Life Time");
            using (new EditorGUI.DisabledScope(!P("haveLifeTime").boolValue))
                F("lifeTime", "Life Time (giây)");
            EditorGUILayout.Space();

            F("attack", "Item Sentient");
        });
    }

    private void DrawPassive()
    {
        Section("passive", "Passive Effects (khi mặc / cầm)", () =>
        {
            EditorGUILayout.HelpBox(
                "Modify dạng stat có hiệu lực suốt lúc item đang được mặc hoặc cầm trên tay.\n" +
                "Key: gõ tên bất kỳ hoặc chọn ▾ (MaxHP, MaxMP, ArmorBoost, SpeedBoost, AttackPowerBoost...). Script đọc bằng health.GetValue(\"key\", giáTrịGốc).\n" +
                "Mode Flat = cộng thẳng; Percent = cộng theo % (Value 10 = +10%). Giá trị âm = debuff.\n" +
                "Buff có thời hạn: đặt cùng các Modify này trong Damage Effects với Time > 0.",
                MessageType.Info);
            DrawModifyList(P("passiveEffects"), "Passive");

            SubSection("passiveDamageEffects", "Passive Damage Effects (tick liên tục)", () =>
            {
                EditorGUILayout.HelpBox(
                    "Effect cùng kiểu với Damage Effects khi dùng/đánh trúng, tự gán lên người mang item mỗi Refresh Time giây (làm mới Time của effect).\n" +
                    "Tháo item KHÔNG xoá effect: nó tự hết theo Time. Đặt Time của effect lớn hơn Refresh Time để không bị hở.\n" +
                    "Effect cần ID (không trống) để được làm mới thay vì cộng thêm mỗi lần.",
                    MessageType.Info);
                F("passiveRefreshTime", "Passive Refresh Time (giây)");
                DrawDamageEffects("passiveDamageEffects");
            });
        });
    }

    private void DrawConsumable()
    {
        Section("consumable", "Consumable Effect", () =>
        {
            F("isConsumable", "Is Consumable", "Bật = stack được, amount = số lượng.");
            if (!P("isConsumable").boolValue) return;

            F("useOnDelete", "Use On Delete");
            F("effectDescription", "Effect Description");
            EditorGUILayout.Space();

            DrawModifyList(P("consumeEffect"), "Effects");
        });
    }

    // Âm thanh click-use: Consumable (dùng), Building (đặt xuống), Petrol Can (đổ xăng vào xe)
    private void DrawUseSound()
    {
        bool consumable = P("isConsumable").boolValue;
        bool building = P("_itemType").enumValueIndex == (int)ItemType.Building;
        bool petrol = P("isPetrolCan").boolValue;
        if (!consumable && !building && !petrol) return;

        Section("usesound", "Use Sound", () =>
        {
            F("useSound", "Use Sound", "Consumable: lúc dùng. Building: lúc đặt. Petrol Can: lúc đổ xăng.");
            F("useSoundDelay", "Delay (s)");
            if (consumable && !petrol)
                F("delayEffectWithSound", "Delay Effect Too", "Hiệu ứng HP/MP/AP cũng trễ theo Delay. Amount vẫn trừ ngay.");
            F("useSoundVolume", "Volume");
            F("useSoundPitchJitter", "Pitch Jitter");
            F("useSoundMaxDistance", "Max Distance");
        });
    }

    private void DrawUsable()
    {
        Section("usable", "Click Use (Petrol Can)", () =>
        {
            EditorGUILayout.HelpBox("Item không phải vũ khí tấn công, cầm trên tay: click = dùng (Consumable) / đặt xuống đất (Item Type = Building).", MessageType.None);
            F("isPetrolCan", "Is Petrol Can", "Cầm can trên tay lại gần xe → xe hiện prompt Refuel. Click không làm gì. Nên bật Is Consumable để stack.");
            if (P("isPetrolCan").boolValue)
            {
                F("fillsTank", "Fills Tank", "Mỗi can đổ đầy bình, bỏ qua Fuel Amount.");
                using (new EditorGUI.DisabledScope(P("fillsTank").boolValue))
                    F("fuelAmount", "Fuel Amount (L)");
            }
        });
    }

    // ------------------------------------------------------------------ attack

    private void DrawAttack()
    {
        Section("attack", "Attack", () =>
        {
            F("canAttack", "Can Attack");
            if (!P("canAttack").boolValue) return;

            SubSection("attackBasic", "Basic", () =>
            {
                F("damage", "Damage");
                F("cooldown", "Cooldown");
                EditorGUILayout.Space();

                F("knockBack", "Knock Back");
                F("knockBack_Duration", "Knock Back Duration");
                F("stun", "Stun (giây)", "Choáng mục tiêu. Dùng giá trị lớn hơn giữa Stun và Knock Back Duration.");
                F("moraleDamage", "Morale Damage", "Độ gan dạ mục tiêu mất mỗi lần trúng (0..1). Cộng với moraleDamage của Projectile/Hitbox Data nếu có.");
                F("userKnockBack", "User Knock Back", "Lực đẩy ngược lên chính người dùng khi tấn công.");
                F("userKnockBack_Duration", "User Knock Back Duration");
                EditorGUILayout.Space();

                F("durability", "Durability (Amount)", "Với vũ khí: amount ban đầu — giảm 1 mỗi lần bắn, đạn nạp tối đa = min(Clip Size, amount).");
                F("weaponType", "Weapon Type");
            });

            SubSection("attackEffects", "Damage Effects", DrawDamageEffects);

            SubSection("attackAnim", "Animation", () =>
            {
                F("swing", "Swing Angle");
                F("swingOffset", "Swing Angle Offset");
                EditorGUILayout.Space();
                F("recoil", "Recoil");
            });

            SubSection("melee", "Melee", () =>
            {
                F("canMelee", "Can Melee");
                if (!P("canMelee").boolValue) return;

                F("hitbox", "Hitbox");
                F("hitboxData", "Data");
                F("mele_manaConsume", "Mana Cost");
            });

            SubSection("shooting", "Shooting", () =>
            {
                F("canShoot", "Can Shoot");
                if (!P("canShoot").boolValue) return;

                F("bulletSpeed", "Bullet Speed");
                F("bulletLifetime", "Bullet Lifetime");
                EditorGUILayout.Space();
                F("spread", "Bullet Spread");
                F("shooting_manaConsume", "Mana Cost / Shot");
                EditorGUILayout.Space();
                F("reload", "Reload Time");
                F("reload_manaConsume", "Mana Cost / Reload");
                EditorGUILayout.Space();
                F("clipSize", "Clip Size");
                F("fireAmount", "Bullets Per Shot");
                F("maxAmmo", "Max Ammo");
                F("emit", "Emit");
                EditorGUILayout.Space();
                F("projectile", "Projectile");
                F("projectileDat", "Projectile Data");
                F("projectilePath", "Projectile Path");
            });
        });
    }

    private void DrawDamageEffects() => DrawDamageEffects("effects");

    private void DrawDamageEffects(string propertyName)
    {
        SerializedProperty list = P(propertyName);

        int removeIndex = -1;
        int moveFrom = -1;
        int moveTo = -1;

        for (int i = 0; i < list.arraySize; i++)
        {
            SerializedProperty effect = list.GetArrayElementAtIndex(i);
            SerializedProperty show = effect.FindPropertyRelative("_show");
            string effectId = effect.FindPropertyRelative("id").stringValue;
            string title = "Effect " + i + (string.IsNullOrEmpty(effectId) ? string.Empty : "  –  " + effectId);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    show.boolValue = EditorGUILayout.Foldout(show.boolValue, title, true);

                    using (new EditorGUI.DisabledScope(i == 0))
                    {
                        if (GUILayout.Button("▲", EditorStyles.miniButtonLeft, GUILayout.Width(24f)))
                        {
                            moveFrom = i;
                            moveTo = i - 1;
                        }
                    }

                    using (new EditorGUI.DisabledScope(i == list.arraySize - 1))
                    {
                        if (GUILayout.Button("▼", EditorStyles.miniButtonMid, GUILayout.Width(24f)))
                        {
                            moveFrom = i;
                            moveTo = i + 1;
                        }
                    }

                    if (GUILayout.Button("✕", EditorStyles.miniButtonRight, GUILayout.Width(24f)))
                        removeIndex = i;
                }

                if (show.boolValue)
                {
                    EditorGUI.indentLevel++;
                    EditorGUILayout.PropertyField(effect.FindPropertyRelative("id"), new GUIContent("ID"));
                    EditorGUILayout.PropertyField(effect.FindPropertyRelative("icon"), new GUIContent("Icon (HUD)"));
                    EditorGUILayout.PropertyField(effect.FindPropertyRelative("displayName"), new GUIContent("Name / Tier (HUD)"));
                    EditorGUILayout.PropertyField(effect.FindPropertyRelative("particleId"), new GUIContent("Particle ID"));
                    EditorGUILayout.PropertyField(effect.FindPropertyRelative("power"), new GUIContent("Power"));
                    EditorGUILayout.PropertyField(effect.FindPropertyRelative("tick"), new GUIContent("Tick (giây)"));
                    EditorGUILayout.PropertyField(effect.FindPropertyRelative("lifeTime"), new GUIContent("Time (giây)"));
                    EditorGUILayout.PropertyField(effect.FindPropertyRelative("canStack"), new GUIContent("Can Stack"));
                    EditorGUILayout.PropertyField(effect.FindPropertyRelative("canOveride"), new GUIContent("Can Overide"));
                    EditorGUILayout.Space();
                    DrawModifyList(effect.FindPropertyRelative("effects"), "Modifiers");
                    EditorGUI.indentLevel--;
                }
            }
        }

        // Thay đổi cấu trúc mảng sau khi vẽ xong để không làm lệch layout
        if (removeIndex >= 0)
            list.DeleteArrayElementAtIndex(removeIndex);
        else if (moveFrom >= 0)
            list.MoveArrayElement(moveFrom, moveTo);

        if (GUILayout.Button("+ Add Damage Effect", GUILayout.Height(26f)))
        {
            int index = list.arraySize;
            list.arraySize++;
            SerializedProperty added = list.GetArrayElementAtIndex(index);
            added.FindPropertyRelative("_show").boolValue = true;
            added.FindPropertyRelative("timer").floatValue = 0f;
            added.FindPropertyRelative("tick").floatValue = 1f;
            added.FindPropertyRelative("lifeTime").floatValue = 0f;
            added.FindPropertyRelative("id").stringValue = string.Empty;
            added.FindPropertyRelative("power").intValue = 1;
            added.FindPropertyRelative("canStack").boolValue = false;
            added.FindPropertyRelative("canOveride").boolValue = false;
            added.FindPropertyRelative("effects").ClearArray();
        }
    }

    // ------------------------------------------------------------------ Modify list

    private void DrawModifyList(SerializedProperty array, string title)
    {
        ReorderableList list = GetModifyList(array, title);

        // ReorderableList không tự theo indentLevel → bù bằng khoảng trống bên trái
        float indent = EditorGUI.indentLevel * 15f;
        int oldIndent = EditorGUI.indentLevel;
        EditorGUI.indentLevel = 0;
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Space(indent + 4f);
            using (new EditorGUILayout.VerticalScope())
            {
                list.DoLayoutList();
            }
        }
        EditorGUI.indentLevel = oldIndent;
    }

    private ReorderableList GetModifyList(SerializedProperty array, string title)
    {
        string key = array.serializedObject.targetObject.GetInstanceID() + ":" + array.propertyPath;

        if (_modifyLists.TryGetValue(key, out ReorderableList cached) && cached != null)
        {
            cached.serializedProperty = array;
            return cached;
        }

        ReorderableList list = null;
        list = new ReorderableList(array.serializedObject, array, true, true, true, true);

        list.drawHeaderCallback = rect => EditorGUI.LabelField(rect, title);

        list.elementHeightCallback = index =>
        {
            float h = EditorGUIUtility.singleLineHeight * 2f + EditorGUIUtility.standardVerticalSpacing + 8f;
            if (index < list.serializedProperty.arraySize)
            {
                SerializedProperty el = list.serializedProperty.GetArrayElementAtIndex(index);
                if (IsPassiveKey(el.FindPropertyRelative("modify_ID").stringValue))
                    h += EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;
            }
            return h;
        };

        list.drawElementCallback = (rect, index, isActive, isFocused) =>
        {
            SerializedProperty element = list.serializedProperty.GetArrayElementAtIndex(index);
            DrawModifyElement(rect, element);
        };

        list.onAddCallback = l =>
        {
            int index = l.serializedProperty.arraySize;
            l.serializedProperty.arraySize++;
            l.index = index;

            SerializedProperty added = l.serializedProperty.GetArrayElementAtIndex(index);
            added.FindPropertyRelative("_show").boolValue = false;
            added.FindPropertyRelative("modify_ID").stringValue = string.Empty;
            added.FindPropertyRelative("modify_Type").enumValueIndex = (int)ValueType.Int;
            added.FindPropertyRelative("modify_Des").stringValue = string.Empty;
            added.FindPropertyRelative("modify_IntValue").intValue = 0;
            added.FindPropertyRelative("modify_FloatValue").floatValue = 0f;
            added.FindPropertyRelative("modify_BoolValue").boolValue = false;
            added.FindPropertyRelative("modify_StringValue").stringValue = string.Empty;
            added.FindPropertyRelative("modify_Mode").enumValueIndex = (int)ModifyMode.Flat;
        };

        _modifyLists[key] = list;
        return list;
    }

    private static void DrawModifyElement(Rect rect, SerializedProperty modify)
    {
        float line = EditorGUIUtility.singleLineHeight;
        float spacing = EditorGUIUtility.standardVerticalSpacing;
        rect.y += 4f;

        float half = rect.width * 0.5f;
        Rect keyRect = new Rect(rect.x, rect.y, half - 4f, line);
        Rect typeRect = new Rect(rect.x + half, rect.y, half, line);
        Rect valueRect = new Rect(rect.x, rect.y + line + spacing, half - 4f, line);
        Rect desRect = new Rect(rect.x + half, rect.y + line + spacing, half, line);

        SerializedProperty type = modify.FindPropertyRelative("modify_Type");
        string valueField;
        switch ((ValueType)type.enumValueIndex)
        {
            case ValueType.Int: valueField = "modify_IntValue"; break;
            case ValueType.Float: valueField = "modify_FloatValue"; break;
            case ValueType.Bool: valueField = "modify_BoolValue"; break;
            default: valueField = "modify_StringValue"; break;
        }

        float oldLabelWidth = EditorGUIUtility.labelWidth;
        EditorGUIUtility.labelWidth = 42f;

        // Key: ô nhập + nút ▾ chọn nhanh trong danh sách key đã biết
        SerializedProperty keyProp = modify.FindPropertyRelative("modify_ID");
        Rect keyField = new Rect(keyRect.x, keyRect.y, keyRect.width - 22f, line);
        Rect keyButton = new Rect(keyRect.xMax - 20f, keyRect.y, 20f, line);
        EditorGUI.PropertyField(keyField, keyProp, new GUIContent("Key"));
        if (EditorGUI.DropdownButton(keyButton, GUIContent.none, FocusType.Passive))
        {
            GenericMenu menu = new GenericMenu();
            foreach (string k in ModifyKeys.Suggested) AddKeyItem(menu, "Passive/" + k, k, keyProp);
            foreach (string k in ModifyKeys.LegacyActions) AddKeyItem(menu, "Instant/" + k, k, keyProp);
            menu.DropDown(keyButton);
        }

        EditorGUI.PropertyField(typeRect, type, new GUIContent("Type"));
        EditorGUI.PropertyField(valueRect, modify.FindPropertyRelative(valueField), new GUIContent("Value"));
        EditorGUI.PropertyField(desRect, modify.FindPropertyRelative("modify_Des"), new GUIContent("Des"));

        if (IsPassiveKey(keyProp.stringValue))
        {
            Rect modeRect = new Rect(rect.x, rect.y + (line + spacing) * 2f, half - 4f, line);
            Rect hintRect = new Rect(rect.x + half, modeRect.y, half, line);
            SerializedProperty mode = modify.FindPropertyRelative("modify_Mode");
            EditorGUI.PropertyField(modeRect, mode, new GUIContent("Mode"));

            SerializedProperty num = modify.FindPropertyRelative(valueField);
            bool numeric = (ValueType)type.enumValueIndex == ValueType.Int || (ValueType)type.enumValueIndex == ValueType.Float;
            if (!numeric)
                EditorGUI.LabelField(hintRect, "Type phải là Int hoặc Float", EditorStyles.miniLabel);
            else
            {
                float v = (ValueType)type.enumValueIndex == ValueType.Int ? num.intValue : num.floatValue;
                string sign = v >= 0f ? "+" : string.Empty;
                string text = (ModifyMode)mode.enumValueIndex == ModifyMode.Percent ? sign + v + "%" : sign + v;
                EditorGUI.LabelField(hintRect, "→ " + text, EditorStyles.miniLabel);
            }
        }

        EditorGUIUtility.labelWidth = oldLabelWidth;
    }

    private static bool IsPassiveKey(string key)
    {
        return !string.IsNullOrEmpty(key) && !ModifyKeys.IsLegacyAction(key);
    }

    private static void AddKeyItem(GenericMenu menu, string path, string key, SerializedProperty keyProp)
    {
        string propPath = keyProp.propertyPath;
        SerializedObject so = keyProp.serializedObject;
        menu.AddItem(new GUIContent(path), keyProp.stringValue == key, () =>
        {
            so.Update();
            so.FindProperty(propPath).stringValue = key;
            so.ApplyModifiedProperties();
        });
    }
}