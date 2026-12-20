#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

[CustomEditor(typeof(ShopData))]
public class ShopDataEditor : Editor
{
    private ReorderableList _list;
    private float _priceRate = 1f;

    private void OnEnable()
    {
        _list = new ReorderableList(serializedObject, serializedObject.FindProperty("shop"), true, true, true, true);
        _list.drawHeaderCallback = r => EditorGUI.LabelField(r, "Hàng bán  (icon · item · giá · value gốc)");
        _list.elementHeight = 26f;
        _list.drawElementCallback = DrawRow;
        _list.onAddCallback = l =>
        {
            int i = l.serializedProperty.arraySize++;
            SerializedProperty e = l.serializedProperty.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("item").objectReferenceValue = null;
            e.FindPropertyRelative("cost").intValue = 0;
        };
    }

    private void DrawRow(Rect r, int index, bool active, bool focused)
    {
        SerializedProperty e = _list.serializedProperty.GetArrayElementAtIndex(index);
        SerializedProperty itemProp = e.FindPropertyRelative("item");
        SerializedProperty costProp = e.FindPropertyRelative("cost");
        var item = itemProp.objectReferenceValue as Item;

        r.y += 3f;
        r.height = EditorGUIUtility.singleLineHeight;
        if (item != null && item.icon != null)
        {
            Texture preview = AssetPreview.GetAssetPreview(item.icon);
            if (preview != null) GUI.DrawTexture(new Rect(r.x, r.y - 1f, 20f, 20f), preview, ScaleMode.ScaleToFit);
        }

        float itemWidth = Mathf.Max(60f, r.width - 24f - 80f - 60f - 12f);
        EditorGUI.PropertyField(new Rect(r.x + 24f, r.y, itemWidth, r.height), itemProp, GUIContent.none);
        float x = r.x + 30f + itemWidth;
        costProp.intValue = Mathf.Max(0, EditorGUI.IntField(new Rect(x, r.y, 80f, r.height), costProp.intValue));
        EditorGUI.LabelField(new Rect(x + 86f, r.y, 60f, r.height), item != null ? item.value.ToString() : "-");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        var data = (ShopData)target;

        SerializedProperty canSell = serializedObject.FindProperty("canSell");
        EditorGUILayout.PropertyField(canSell, new GUIContent("Shop thu mua (Can Sell)"));
        if (canSell.boolValue)
            EditorGUILayout.HelpBox("Shop này chỉ mở giao diện bán đồ, danh sách hàng bên dưới không được dùng.", MessageType.Info);

        _list.DoLayoutList();
        DrawDropArea();
        serializedObject.ApplyModifiedProperties();

        DrawWarnings(data);
        DrawTools(data);
    }

    private void DrawDropArea()
    {
        Rect area = GUILayoutUtility.GetRect(0f, 40f, GUILayout.ExpandWidth(true));
        GUI.Box(area, "Kéo nhiều Item thả vào đây để thêm");

        Event ev = Event.current;
        if ((ev.type != EventType.DragUpdated && ev.type != EventType.DragPerform) || !area.Contains(ev.mousePosition)) return;

        Item[] dropped = DragAndDrop.objectReferences.OfType<Item>().ToArray();
        if (dropped.Length == 0) return;

        DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
        if (ev.type == EventType.DragPerform)
        {
            DragAndDrop.AcceptDrag();
            SerializedProperty list = _list.serializedProperty;
            var existing = new HashSet<Object>();
            for (int i = 0; i < list.arraySize; i++)
                existing.Add(list.GetArrayElementAtIndex(i).FindPropertyRelative("item").objectReferenceValue);

            foreach (Item item in dropped)
            {
                if (!existing.Add(item)) continue;   // đã có thì bỏ qua
                SerializedProperty e = list.GetArrayElementAtIndex(list.arraySize++);
                e.FindPropertyRelative("item").objectReferenceValue = item;
                e.FindPropertyRelative("cost").intValue = item.value;
            }
        }
        ev.Use();
    }

    private void DrawWarnings(ShopData data)
    {
        if (data.shop == null) return;
        if (data.shop.Any(t => t.item == null))
            EditorGUILayout.HelpBox("Có dòng chưa gán Item: mở shop sẽ bị lỗi.", MessageType.Error);

        string[] duplicates = data.shop.Where(t => t.item != null)
            .GroupBy(t => t.item.itemID).Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
        if (duplicates.Length > 0)
            EditorGUILayout.HelpBox("Item bị trùng: " + string.Join(", ", duplicates), MessageType.Warning);

        if (data.shop.Any(t => t.item != null && t.cost <= 0))
            EditorGUILayout.HelpBox("Có item giá 0.", MessageType.Warning);
    }

    private void DrawTools(ShopData data)
    {
        if (data.shop == null) return;
        EditorGUILayout.Space();
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Xếp theo tên"))
                Change(data, () => data.shop = data.shop.OrderBy(t => t.item != null ? t.item.itemName : "").ToList());
            if (GUILayout.Button("Xếp theo giá"))
                Change(data, () => data.shop = data.shop.OrderBy(t => t.cost).ToList());
            if (GUILayout.Button("Xóa dòng trống"))
                Change(data, () => data.shop.RemoveAll(t => t.item == null));
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            _priceRate = EditorGUILayout.FloatField("Giá = value ×", _priceRate);
            if (GUILayout.Button("Áp dụng cho tất cả", GUILayout.Width(140f)))
                Change(data, () =>
                {
                    foreach (Trade t in data.shop)
                        if (t.item != null) t.cost = Mathf.Max(0, Mathf.RoundToInt(t.item.value * _priceRate));
                });
        }
    }

    private void Change(ShopData data, System.Action action)
    {
        Undo.RecordObject(data, "Edit shop");
        action();
        EditorUtility.SetDirty(data);
        serializedObject.Update();
    }
}
#endif
