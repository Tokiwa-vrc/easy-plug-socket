// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using System.IO;
using UnityEditor;
using UnityEngine;

namespace DeepBlue.EasyPlugSocket.Editor
{
    internal static class EPSTools
    {
        [MenuItem("Tools/Easy Plug Socket/書き換えたシェーダーを作り直す", priority = 40)]
        private static void ClearShaders()
        {
            ShaderPatcher.ClearCache();
            if (Directory.Exists(ShaderPatcher.OutputFolder))
            {
                AssetDatabase.DeleteAsset(ShaderPatcher.OutputFolder);
            }
            AssetDatabase.Refresh();
            Debug.Log("[EPS] 書き換えたシェーダーを消しました。次のアップロード（または再生）で作り直されます。");
        }

        [MenuItem("GameObject/Easy Plug Socket/EPS Socket を追加", false, 20)]
        private static void AddSocket(MenuCommand command)
        {
            var parent = command.context as GameObject;
            var go = new GameObject("EPS Socket");
            Undo.RegisterCreatedObjectUndo(go, "EPS Socket を追加");
            if (parent != null) go.transform.SetParent(parent.transform, false);
            Undo.AddComponent<EPSSocket>(go);
            Selection.activeGameObject = go;
        }

        [MenuItem("GameObject/Easy Plug Socket/選んだものをプラグにする", false, 21)]
        private static void AddPlug(MenuCommand command)
        {
            var target = command.context as GameObject;
            if (target == null) target = Selection.activeGameObject;
            EPSPlugSetup.MakePlug(target);
        }
    }
}
