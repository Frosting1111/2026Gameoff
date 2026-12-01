#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
namespace Shift.Integration
{
    public static class ShiftSceneTextCleanup
    {
        public static string RemoveSigns()
        {
            if(EditorApplication.isPlaying)throw new Exception("Stop Play Mode first");
            string original=UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;
            var rows=new List<string>();int total=0;
            foreach(var path in Directory.GetFiles("Assets/Shift/Maps","*.unity",SearchOption.AllDirectories).Concat(Directory.GetFiles("Assets/Shift/ChapterMaps","*.unity")))
            {
                var scene=EditorSceneManager.OpenScene(path);var texts=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<TextMesh>(true)).ToArray();
                if(texts.Length==0)continue;
                string backup="Backups/20261130_Playability/"+path;Directory.CreateDirectory(Path.GetDirectoryName(backup));if(!File.Exists(backup))File.Copy(path,backup);
                foreach(var text in texts)
                {
                    rows.Add(path+"\t"+text.text.Replace('\n',' '));
                    var renderer=text.GetComponent<MeshRenderer>();if(renderer)UnityEngine.Object.DestroyImmediate(renderer);
                    UnityEngine.Object.DestroyImmediate(text);total++;
                }
                EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            }
            Directory.CreateDirectory("ArtSource/PlayabilityReview20261130");File.WriteAllLines("ArtSource/PlayabilityReview20261130/removed-scene-signs.tsv",rows);
            EditorSceneManager.OpenScene(original);return "Removed "+total+" scene text presenters";
        }
    }
}
#endif
