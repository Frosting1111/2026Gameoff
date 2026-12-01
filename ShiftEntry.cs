using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
namespace Shift.Integration
{
 public static class ShiftEntry
 {
  [InitializeOnLoadMethod] static void Schedule(){EditorApplication.delayCall+=FirstOpen;}
  static void FirstOpen(){if(EditorApplication.isCompiling||EditorApplication.isPlayingOrWillChangePlaymode)return;var key="SHIFT.EntryOpened."+Directory.GetCurrentDirectory();if(EditorPrefs.GetBool(key))return;var scene=SceneManager.GetActiveScene();if(scene.isDirty)return;if(!string.IsNullOrEmpty(scene.path)&&!scene.path.EndsWith("SampleScene.unity")){EditorPrefs.SetBool(key,true);return;}Open();EditorPrefs.SetBool(key,true);}
  [MenuItem("SHIFT/Open C-00 entry")]
  public static void Open(){var p=Directory.GetFiles("Assets/Shift/Maps","C-00*.unity",SearchOption.AllDirectories).FirstOrDefault();if(p!=null)EditorSceneManager.OpenScene(p);}
 }
}
