using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Shift.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Shift.Integration
{
    // Run in Play Mode. Uses real AudioSources, natural clip endings and frame updates.
    public static class ShiftAudioChecks
    {
        [Serializable] sealed class Report
        {
            public bool passed,contentMappingVerified;
            public List<int> unverifiedVoiceLineIds=new List<int>();
            public List<string> checks=new List<string>();
            public string error;
        }
        static IEnumerator sequence;
        static double next;
        static Report report;
        static ShiftNarrative flow;
        static AudioSource voice;
        static string output="ArtSource/UIVoiceReview/audio-playmode-result.json";
        static bool runInBackground;
        const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
        static object Field(object obj,string name)=>obj.GetType().GetField(name,Private).GetValue(obj);
        static bool MatchesVoice(int id)=>voice.clip==Resources.Load<AudioClip>(flow.Line(id).audio);
        static void Set(object obj,string name,object value)=>obj.GetType().GetField("<"+name+">k__BackingField",Private).SetValue(obj,value);
        static void Check(bool value,string message)
        {if(!value)throw new Exception(message);report.checks.Add(message);}
        public static void Run()
        {
            if(!EditorApplication.isPlaying||sequence!=null)throw new Exception("Enter Play Mode before running audio checks.");
            report=new Report();flow=ShiftNarrative.Instance;
            foreach(var line in flow.Config.lines)
                if(line.id!=9&&line.id!=10&&!line.contentVerified)report.unverifiedVoiceLineIds.Add(line.id);
            report.contentMappingVerified=report.unverifiedVoiceLineIds.Count==0;
            voice=(AudioSource)Field(flow,"voice");
            runInBackground=Application.runInBackground;Application.runInBackground=true;
            // Regression runs must not overwrite the player's progress.
            if(ShiftChapterMap.Instance)ShiftChapterMap.Instance.persistProgress=false;
            sequence=Checks();next=0;EditorApplication.update+=Step;
        }
        static void Step()
        {
            if(EditorApplication.timeSinceStartup<next)return;
            try
            {
                if(!EditorApplication.isPlaying)throw new Exception("Play Mode stopped during checks.");
                Set(flow,"FocusLost",false);
                if(sequence.MoveNext()){next=EditorApplication.timeSinceStartup+Convert.ToDouble(sequence.Current);return;}
                report.passed=true;Finish();
            }
            catch(Exception e){report.error=e.ToString();Finish();}
        }
        static void Finish()
        {
            EditorApplication.update-=Step;sequence=null;
            if(flow)flow.ShowMainMenu();Application.runInBackground=runInBackground;
            Directory.CreateDirectory(Path.GetDirectoryName(output));File.WriteAllText(output,JsonUtility.ToJson(report,true));
            Debug.Log("SHIFT audio regression: "+(report.passed?"PASS":"FAIL")+" ("+report.checks.Count+") "+report.error);
        }
        static IEnumerator Checks()
        {
            var session=ShiftSession.Instance;
            Check(session&&session.ready,"Test scene session ready");
            Check(string.IsNullOrEmpty(flow.ResourceError),"Narration resources valid");
            Check(session.chapter>1&&flow.State.stage=="Free"&&!flow.VoiceActive,"Later chapter preview does not play first-chapter narration");
            var music=flow.GetComponent<ShiftMusic>();
            var main=(AudioSource)Field(music,"current");
            for(int i=0;i<8;i++)
            {
                var clip=Resources.Load<AudioClip>(flow.Config.music[i]);
                Check(clip&&Mathf.Abs(clip.length-60)<.1f,"Music cue "+i+" imported at 60 seconds");
            }
            flow.SetPaused(false);flow.PlayFromSave();yield return 2f;
            main=(AudioSource)Field(music,"current");
            Check(main.isPlaying&&main.clip.name.StartsWith("03_"),"Chapter 2 BGM plays on its owned channel");
            flow.ShowMainMenu();yield return 2f;
            main=(AudioSource)Field(music,"current");
            Check(main.isPlaying&&main.clip.name.StartsWith("01_")&&AudioListener.pause,"Menu BGM source plays while gameplay audio is paused");

            session.chapter=0;session.levelId="C-00";
            flow.Restore(new ShiftNarrativeState());flow.PlayFromSave();yield return .5f;
            Check(voice.isPlaying&&MatchesVoice(1)&&flow.SubtitleId==1,"Opening uses the explicit dialogue 1 binding with subtitle 1");
            int sample=voice.timeSamples;flow.SetPaused(true);yield return .5f;
            Check(!voice.isPlaying&&Math.Abs(voice.timeSamples-sample)<2048,"Pause preserves narration sample position");
            flow.SetPaused(false);yield return .2f;
            Check(voice.isPlaying&&voice.timeSamples>sample,"Resume continues the same voice sample position");

            var seen=new List<int>();double deadline=EditorApplication.timeSinceStartup+35;
            while(flow.State.stage=="Opening"&&EditorApplication.timeSinceStartup<deadline)
            {
                if(flow.SubtitleId>0&&!seen.Contains(flow.SubtitleId))
                {seen.Add(flow.SubtitleId);Check(voice.clip&&MatchesVoice(flow.SubtitleId),"Opening uses the configured audio/subtitle pair: "+flow.SubtitleId);}
                yield return .1f;
            }
            Check(flow.State.openingDone&&string.Join(",",seen)=="1,2,3,4,5","Opening finishes in order 1 to 5 through natural audio completion");
            Check(!flow.VoiceActive&&flow.SubtitleId==0,"Completed opening clears both voice and subtitle");

            session.chapter=1;session.levelId="1-01";
            flow.Restore(new ShiftNarrativeState {openingDone=true,stage="Free",lineId=0});yield return .3f;
            Check(flow.State.stage=="Intro"&&flow.SubtitleId==6&&MatchesVoice(6),"PDF first-chapter sequence starts at dialogue ID 6");
            Check(!flow.State.abilitiesUnlocked,"Intro keeps abilities locked until its final voice completes");
            seen.Clear();deadline=EditorApplication.timeSinceStartup+25;
            while(flow.State.stage=="Intro"&&EditorApplication.timeSinceStartup<deadline)
            {
                if(flow.SubtitleId>0&&!seen.Contains(flow.SubtitleId))
                {seen.Add(flow.SubtitleId);Check(voice.clip&&MatchesVoice(flow.SubtitleId),"Intro uses the configured audio/subtitle pair: "+flow.SubtitleId);}
                yield return .1f;
            }
            Check(string.Join(",",seen)=="6,7,8"&&flow.State.abilitiesUnlocked,"PDF intro naturally completes 6 to 8 before ability unlock");
            Check(flow.SubtitleId==9&&!voice.isPlaying,"Instruction 9 is silent");
            yield return 4.2f;
            Check(flow.SubtitleId==10&&!voice.isPlaying,"Instruction 10 is silent");
            yield return 4.2f;
            flow.OnLevelCompleted("1-01");yield return .3f;
            Check(flow.SubtitleId==11&&MatchesVoice(11),"Completion feedback starts the explicit dialogue 11 binding");
            deadline=EditorApplication.timeSinceStartup+15;
            while(!flow.State.feedbackDone&&EditorApplication.timeSinceStartup<deadline)
            {
                if(flow.SubtitleId==12&&!seen.Contains(12))
                {seen.Add(12);Check(voice.clip&&MatchesVoice(12),"Completion feedback uses the explicit dialogue 12 binding");}
                yield return .1f;
            }
            Check(flow.State.feedbackDone&&!flow.VoiceActive,"Completion feedback ends once without overlapping voices");
            flow.Restore(new ShiftNarrativeState {openingDone=true,stage="Intro",lineId=6});
            Check(flow.State.lineId==6,"Restoring dialogue 6 does not skip the PDF clinical announcement");
            flow.Restore(new ShiftNarrativeState {openingDone=true,introDone=true,abilitiesUnlocked=true,feedbackDone=true,stage="Free",lineId=0});

            session.levelId="1-02";
            typeof(ShiftNarrative).GetMethod("StartRandomLine",Private).Invoke(flow,new object[]{"1-02"});yield return .3f;
            Check(flow.VoiceActive&&flow.SubtitleId>=13&&flow.SubtitleId<=17,"Random narration uses only its assigned pool");
            session.levelId="1-03";yield return .6f;
            Check(!flow.VoiceActive&&flow.SubtitleId==0&&flow.State.randomPlayed.Count==0,"Moving to another unit cancels an unfinished random voice without consuming it");
            Check(flow.State.randomRemaining>=flow.Config.randomIntervalMin-2,"Cancelled random voice waits a full cooldown");

            flow.State.stage="Feedback";flow.State.lineId=11;
            typeof(ShiftNarrative).GetMethod("TickVoice",Private).Invoke(flow,new object[]{11,0f});
            typeof(ShiftNarrative).GetMethod("TickVoice",Private).Invoke(flow,new object[]{12,0f});
            Check(MatchesVoice(12)&&flow.SubtitleId==12,"Changing a line replaces old audio before displaying the new subtitle");
            flow.Config.endingLookSeconds=.2f;flow.Config.endingFadeSeconds=.2f;flow.Config.endingHoldSeconds=.2f;
            flow.Config.returnToMainMenuAfterEnding=false;
            flow.BeginEndingReturn();yield return .8f;
            Check(flow.State.stage=="EndingVoice"&&flow.BlackAlpha==1&&MatchesVoice(18)&&flow.SubtitleId==18,"Ending line 18 starts on black using its explicit audio binding");
            main=(AudioSource)Field(music,"current");
            Check(main.clip.name.StartsWith("08_")&&!main.loop,"Ending music plays without looping");
            yield return 6f;
            Check(flow.State.endingDone&&!voice.isPlaying&&string.IsNullOrEmpty(flow.ResourceError),"Ending naturally completes without voice errors");
            Check(UnityEngine.Object.FindObjectsByType<ShiftNarrative>(FindObjectsSortMode.None).Length==1,"One narration authority owns all spoken lines");
        }
    }
}
