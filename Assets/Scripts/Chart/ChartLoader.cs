using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[System.Serializable]
public class Note
{
    public string uuid;
    public double songPos;
    public double beat;
    public int lane;
}

[System.Serializable]
public class Link
{
    public string uuid;
    public string startNote;
    public string endNote;
}

[System.Serializable]
public class Chart
{
    public string uuid;
    public string name;
    public int laneCount;
    public Note[] notes;
    public Link[] links;
}

[System.Serializable]
public class BeatMap
{
    public string bgm;
    public string bpm;
    public string offset;
    public Chart[] charts;
}

public class ChartLoader : MonoBehaviour
{
    public TextAsset ChartFile; // should ChartLoader hold the chart or should all references be passed to RhythmController
    public float Bpm { get; private set; }
    public List<double> Checkpoints { get; private set; }
    public List<QteRegion> QteRegions { get; private set; }
    public double MinSubBeat = 0.25;

    public List<NoteData> LoadChart()
    {
        BeatMap beatMapJson = JsonUtility.FromJson<BeatMap>(ChartFile.text);
        List<NoteData> notes  = new List<NoteData>();
        Chart chart = beatMapJson.charts[0]; // assuming there is only one chart per song
        Bpm = float.Parse(beatMapJson.bpm, System.Globalization.CultureInfo.InvariantCulture);
        Checkpoints = new List<double>();
        QteRegions = new List<QteRegion>();
    
        foreach (Note note in chart.notes)
        {
            NoteData noteData = new NoteData();
            noteData.Id = note.uuid;
            noteData.Beat = note.beat;
            noteData.Time = note.songPos / 1000.0;
            noteData.EndTime = noteData.Time;
            noteData.Lane = note.lane - 1;
            noteData.Input = InputType.Jump;
            noteData.IsCheckpoint = false;

            bool isEnd = false;
            bool isStart = false;
            foreach (Link link in chart.links)
            {
                if (note.uuid == link.endNote)
                    isEnd = true;
                if (link.startNote != note.uuid)
                    continue;
                
                isStart = true;

                Note startNote = GetNote(chart.notes, link.startNote);
                Note endNote = GetNote(chart.notes, link.endNote);
                
                if (startNote == null || endNote == null)
                    continue;
                
                if (Math.Abs(startNote.beat - endNote.beat) <= 0)
                {
                    // direction of lane change / turn
                    noteData.Input = startNote.lane < endNote.lane ? InputType.Right : InputType.Left;
                    // turn
                    noteData.IsTurn = Math.Abs(startNote.lane - endNote.lane) == 2;
                }
                // roll
                else if (endNote.beat - startNote.beat <= MinSubBeat)
                    noteData.Input = InputType.Roll;
                // hold
                else if (endNote.songPos - startNote.songPos < 5000)
                {
                    noteData.Input = InputType.Hold;
                    noteData.EndTime = endNote.songPos / 1000.0;
                }
                // QTE
                else if (endNote.songPos - startNote.songPos >= 5000)
                {
                    QteRegions.Add(new QteRegion { StartTime = noteData.Time, EndTime = endNote.songPos / 1000.0 });
                    noteData.Input = InputType.QTE;
                }
            }
            
            if (isEnd && !isStart)
                continue;

            if (noteData.Input == InputType.QTE)
                continue;
            
            notes.Add(noteData);
        }
        
        notes.Sort((x, y) => x.Time.CompareTo(y.Time));
        
        // QTE
        for (int i = 0; i < notes.Count; i++)
        {
            NoteData n = notes[i];
            if (n.Input != InputType.Jump || n.Lane != 1) continue;
            foreach (QteRegion r in QteRegions)
                if (n.Time >= r.StartTime && n.Time <= r.EndTime)
                {
                    n.Input = InputType.QTE;
                    notes[i] = n;
                    break;
                }
        }

        // checkpoint
        for (int i = 0; i < notes.Count - 1; i++)
        {
            NoteData a = notes[i];
            NoteData b = notes[i + 1];
            if (a.IsTurn && b.IsTurn && (a.Input != b.Input) && (b.Beat - a.Beat <= MinSubBeat))
            {
                a.IsCheckpoint = true;
                a.IsTurn = false;
                notes[i] = a;
                notes.RemoveAt(i + 1);
                Checkpoints.Add(a.Time);
            }
        }
        
        Checkpoints.Sort();
        return notes;
    }
    
    private Note GetNote(Note[] notes, string uuid)
    {
        foreach (Note note in notes)
        {
            if (note.uuid == uuid)
                return note;
        }
        return null;
    }
}