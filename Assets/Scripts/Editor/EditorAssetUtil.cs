using UnityEditor;
using UnityEngine;

namespace MH.EditorTools
{
    internal static class EditorAssetUtil
    {
        /// <summary>載入或建立 ScriptableObject 資產。created = true 表示是新建立的（可寫入預設數值）。</summary>
        public static T LoadOrCreate<T>(string folder, string assetName, out bool created) where T : ScriptableObject
        {
            EnsureFolder(folder);
            string path = $"{folder}/{assetName}.asset";

            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null)
            {
                created = false;
                return asset;
            }

            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            created = true;
            return asset;
        }

        public static T LoadOrCreate<T>(string folder, string assetName) where T : ScriptableObject
            => LoadOrCreate<T>(folder, assetName, out _);

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;

            string parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
            string leaf = System.IO.Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        public static GameObject CreatePrimitiveChild(PrimitiveType type, string name, Transform parent,
                                                      Vector3 localPosition, Vector3 localScale, bool keepCollider = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = localScale;
            return go;
        }

        /// <summary>確保 Physics Layer 存在（找空的 User Layer 8~31 填入）。回傳 layer index，失敗回傳 -1。</summary>
        public static int EnsureLayer(string layerName)
        {
            int existing = LayerMask.NameToLayer(layerName);
            if (existing >= 0) return existing;

            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0) return -1;

            var tagManager = new SerializedObject(assets[0]);
            var layers = tagManager.FindProperty("layers");
            if (layers == null) return -1;

            for (int i = 8; i < layers.arraySize; i++)
            {
                var element = layers.GetArrayElementAtIndex(i);
                if (!string.IsNullOrEmpty(element.stringValue)) continue;
                element.stringValue = layerName;
                tagManager.ApplyModifiedProperties();
                Debug.Log($"[MH] 新增 Layer {i}: {layerName}");
                return i;
            }

            Debug.LogWarning($"[MH] 沒有空的 User Layer 可建立 {layerName}。");
            return -1;
        }

        public static void SetLayerRecursively(GameObject go, int layer)
        {
            if (layer < 0) return;
            go.layer = layer;
            foreach (Transform child in go.transform) SetLayerRecursively(child.gameObject, layer);
        }

        public static void SetMaterialColor(GameObject go, Color color)
        {
            var renderer = go.GetComponent<Renderer>();
            if (renderer == null) return;

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return;

            var mat = new Material(shader) { name = go.name + "_Mat" };
            mat.SetColor("_BaseColor", color);
            renderer.sharedMaterial = mat;
        }
    }
}
