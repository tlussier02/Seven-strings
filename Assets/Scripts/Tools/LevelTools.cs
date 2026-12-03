using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[DefaultExecutionOrder(-100)]
public class LevelTools : MonoBehaviour
{
    public ChartLoader ChartLoader;
    public PlayerController Player;
    public ScheduledAudioPlayer ScheduledAudioPlayer;
    public GameObject BeatPrefab;
    public GameObject LaneSegmentPrefab;
    public GameObject RollObstaclePrefab;
    public GameObject CheckpointPrefab;
    public Transform TrackParent;
    public Transform BeatParent;
    public Material LaneMaterialA;
    public Material LaneMaterialB;
    public Vector3 LaneOffset;

    public int SegmentsPerBeat = 4;
    public int ExtraStartSegments = 2;
    public int ExtraEndSegments = 5;
    public float InsetSegments = 0.5f;
    public float JumpLengthBeats = 1f;
    public float RollLengthBeats = 1f;
    public float ObstacleHeight = 1.5f;

    private TrackPath TrackPath;
    private List<(double time, InputType direction)> Turns;
    private float LaneWidth => LaneSegmentPrefab.transform.localScale.x;
    private float SegmentSize => LaneWidth;
    private double SecondsPerStep => 60.0 / ChartLoader.Bpm / SegmentsPerBeat;
    private float RequiredSpeed => (float)(SegmentSize / SecondsPerStep);

    private struct TurnPad
    {
        public Vector3 Center; 
        public Vector3 Heading;
    }
    
    private struct RollObstacle
    {
        public int StartStep;
        public int LengthSteps;
        public int Lane;
    }

    private struct InsetSegment
    {
        public int Lane;
        public float StartDistance;
        public float Length;
    }
    
    void Awake()
    {
        PlaceTrack();
        if (Application.isPlaying)
            Player.SetPath(TrackPath, Turns);
    }
    
    [ContextMenu("Clear All")]
    public void ClearTracks()
    {
        ClearChildren(TrackParent);
        ClearChildren(BeatParent);
    }
    
    [ContextMenu("Place Beats")]
    public void PlaceBeats()
    {
        ClearChildren(BeatParent);
        List<NoteData> notes = ChartLoader.LoadChart();
        SyncPlayerSpeed();
        BuildPath(notes);
        
        Vector3 start = Player.transform.position;
        Vector3 forward = Player.transform.forward;
        Vector3 right = Player.transform.right;
        float laneWidth = LaneSegmentPrefab.transform.localScale.x;

        foreach (NoteData note in notes)
        {
            if (note.IsCheckpoint)
                continue;

            if (note.Input == InputType.QTE)
                continue;
            
            float length = (float)((note.EndTime - note.Time) * Player.PlayerSpeed);
            float distance = (float)(note.Time * Player.PlayerSpeed);
            
            Vector3 pos;
            if (note.IsTurn)
            {
                int turnStep = TimeToStep(note.Time, SecondsPerStep);
                pos = TrackPath.CenterAt(turnStep) + LaneOffset;
            }
            else
            {
                pos = TrackPosition(distance + length / 2f, note.Lane);
            }
            pos.y = BeatPrefab.transform.position.y;
            
            GameObject beat = Instantiate(BeatPrefab, pos, TrackRotation(distance), BeatParent);
            beat.name = $"{note.Input}_{note.Time}";
            if (note.IsHold)
                beat.transform.localScale = new Vector3(beat.transform.localScale.x, beat.transform.localScale.y, length);
        }
    }
    
    [ContextMenu("Place Track")]
    public void PlaceTrack()
    {
        ClearChildren(TrackParent);
        List<NoteData> notes = ChartLoader.LoadChart();
        if (notes.Count == 0)
            return;
        SyncPlayerSpeed();
        BuildPath(notes);
        
        TrackLayout layout = BuildLayout(notes, SecondsPerStep);
        SpawnTiles(layout, SegmentSize);
        SpawnTurnPads(layout, SegmentSize);
        SpawnInsetSegments(layout);
        SpawnObstacles(layout, SegmentSize);
        SpawnCheckpoints();
    }

    private void SyncPlayerSpeed()
    {
        Player.PlayerSpeed = RequiredSpeed;
    }

    private class TrackLayout
    {
        public int TotalSteps;
        public bool[,] HasTrack;
        public bool[,] IsGap;
        public bool[] IsPad;
        public List<RollObstacle> Obstacles = new List<RollObstacle>();
        public List<InsetSegment> InsetSegments = new List<InsetSegment>();
        public List<InsetSegment> LaneChangeSegments = new List<InsetSegment>();
        public List<TurnPad> TurnPads = new List<TurnPad>();

        public TrackLayout(int totalSteps)
        {
            TotalSteps = totalSteps;
            HasTrack = new bool[totalSteps, 3];
            IsGap = new bool[totalSteps, 3];
            IsPad = new bool[totalSteps];
        }

        public void MarkTrack(int step, int lane)
        {
            if (step >= 0 && step < TotalSteps)
                HasTrack[step, lane] = true;
        }

        public void MarkGap(int step, int lane)
        {
            if (step >= 0 && step < TotalSteps)
                IsGap[step, lane] = true;
        }
    }
    
    private void BuildPath(List<NoteData> notes)
    {
        var turnSteps = new Dictionary<int, InputType>();
        Turns = new List<(double time, InputType direction)>();
        foreach (NoteData note in notes)
            if (note.IsTurn)
            {
                turnSteps[TimeToStep(note.Time, SecondsPerStep)] = note.Input;
                Turns.Add((note.Time, note.Input));
            }

        TrackPath = new TrackPath(Player.transform.position, Player.transform.forward, SegmentSize, SecondsPerStep, -ExtraStartSegments, CalculateTotalSteps(notes, SecondsPerStep), turnSteps);
    }
    

    private TrackLayout BuildLayout(List<NoteData> notes, double secondsPerStep)
    {
        TrackLayout layout = new TrackLayout(CalculateTotalSteps(notes, secondsPerStep));
        int currentLane = 1;
        int fillStep = 0;

        foreach (NoteData note in notes)
        {
            if (note.IsCheckpoint) continue;
            int noteStep = TimeToStep(note.Time, secondsPerStep);

            for (; fillStep < noteStep; fillStep++)
                layout.MarkTrack(fillStep, currentLane);
            
            if (note.IsTurn)
            {
                layout.TurnPads.Add(new TurnPad { Center = TrackPath.CenterAt(noteStep), Heading = TrackPath.HeadingAt(noteStep - 1) });
                for (int s = noteStep - 1; s <= noteStep + 1; s++)
                    if (s >= 0 && s < layout.TotalSteps)
                        layout.IsPad[s] = true;
                currentLane = 1;
                continue;
            }

            
            if (!note.IsCheckpoint && note.Lane != currentLane)
                Debug.LogWarning($"Note {note.Id} ({note.Input}) at {note.Time:F2}s is in lane {note.Lane} but the path is in lane {currentLane}");
           
            switch (note.Input)
            {
                case InputType.Left:
                case InputType.Right:
                    currentLane = AddLaneChange(layout, note, noteStep, currentLane);
                    break;
                case InputType.Jump:
                    AddJumpGap(layout, noteStep, currentLane);
                    break;
                case InputType.Roll:
                    AddRollObstacle(layout, noteStep, currentLane);
                    break;
            }
        }

        for (; fillStep < layout.TotalSteps; fillStep++)
            layout.MarkTrack(fillStep, currentLane);

        return layout;
    }

    private int CalculateTotalSteps(List<NoteData> notes, double secondsPerStep)
    {
        int lastNoteStep = TimeToStep(notes[notes.Count - 1].Time, secondsPerStep);
        int audioLengthSteps = 0;
        
        if (ScheduledAudioPlayer != null)
            audioLengthSteps = (int)System.Math.Ceiling(ScheduledAudioPlayer.GetMaxLength() / secondsPerStep);
        
        return Mathf.Max(lastNoteStep, audioLengthSteps) + ExtraEndSegments;
    }

    private int TimeToStep(double time, double secondsPerStep)
    {
        return (int)System.Math.Round(time / secondsPerStep);
    }

    private int AddLaneChange(TrackLayout layout, NoteData note, int noteStep, int currentLane)
    {
        int targetLane = Mathf.Clamp(currentLane + (note.Input == InputType.Right ? 1 : -1), 0, 2);

        if (targetLane == currentLane)
            Debug.LogWarning($"{note.Input} at {note.Time:F2}s has no lane to move into");

        layout.MarkTrack(noteStep, currentLane);
        layout.IsGap[noteStep, currentLane] = false;
        
        float insetLength = InsetSegments * SegmentSize;
        float boundary = noteStep * SegmentSize;

        layout.LaneChangeSegments.Add(new InsetSegment
        {
            Lane = currentLane,
            StartDistance = boundary + SegmentSize / 2f,
            Length = insetLength
        });

        layout.LaneChangeSegments.Add(new InsetSegment
        {
            Lane = targetLane,
            StartDistance = boundary - SegmentSize / 2f - insetLength,
            Length = insetLength
        });
        
        return targetLane;
    }

    private void AddJumpGap(TrackLayout layout, int noteStep, int lane)
    {
        float jumpLengthSegments = JumpLengthBeats * SegmentsPerBeat;
        int firstGap = Mathf.CeilToInt(noteStep + InsetSegments + 0.5f);
        int lastGap = Mathf.FloorToInt(noteStep + jumpLengthSegments - InsetSegments - 0.5f);

        if (lastGap < firstGap)
        {
            Debug.LogWarning($"Jump at step {noteStep}: inset {InsetSegments} leaves no gap");
            return;
        }

        for (int step = firstGap; step <= lastGap; step++)
            layout.MarkGap(step, lane);

        if (InsetSegments <= 0)
            return;

        float segmentSize = SegmentSize;
        float insetLength = InsetSegments * segmentSize;

        float gapStart = (firstGap - 0.5f) * segmentSize;
        float gapEnd = (lastGap + 0.5f) * segmentSize;

        float remainingStart = insetLength;

        while (remainingStart > 0)
        {
            float tileLength = Mathf.Min(1f, remainingStart / segmentSize) * segmentSize;
            layout.InsetSegments.Add(new InsetSegment
            {
                Lane = lane,
                StartDistance = gapStart + (insetLength - remainingStart),
                Length = tileLength
            });
            
            remainingStart -= tileLength;
        }

        float remainingEnd = insetLength;

        while (remainingEnd > 0)
        {
            float tileLength = Mathf.Min(1f, remainingEnd / segmentSize) * segmentSize;
            remainingEnd -= tileLength;
            layout.InsetSegments.Add(new InsetSegment
            {
                Lane = lane,
                StartDistance = gapEnd - (insetLength - remainingEnd),
                Length = tileLength
            });
        }
    }

    private void AddRollObstacle(TrackLayout layout, int noteStep, int lane)
    {
        layout.Obstacles.Add(new RollObstacle
        {
            StartStep = noteStep,
            LengthSteps = Mathf.RoundToInt(RollLengthBeats * SegmentsPerBeat),
            Lane = lane
        });
    }

    private void SpawnTiles(TrackLayout layout, float segmentLength)
    {
        Vector3 prefabScale = LaneSegmentPrefab.transform.localScale;
        
        for (int step = -ExtraStartSegments; step < layout.TotalSteps; step++)
        {
            if (step >= 0 && layout.IsPad[step])
                continue;
            
            Vector3 center = TrackPath.CenterAt(step);
            Vector3 heading = TrackPath.HeadingAt(step);
            for (int lane = 0; lane < 3; lane++)
            {
                bool placeTile = step < 0 ? lane == 1 : layout.HasTrack[step, lane] && !layout.IsGap[step, lane];

                if (!placeTile)
                    continue;

                Vector3 pos = center + TrackPath.RightOf(heading) * ((lane - 1) * LaneWidth) + LaneOffset;
                GameObject segment = Instantiate(LaneSegmentPrefab, pos, Quaternion.LookRotation(heading), TrackParent);
                segment.transform.localScale = new Vector3(prefabScale.x, prefabScale.y, segmentLength);
                segment.name = $"Track_{step}_Lane{lane}";

                segment.GetComponentInChildren<Renderer>().sharedMaterial =
                    ((step + lane) & 1) == 0 ? LaneMaterialA : LaneMaterialB;
            }
        }
    }

    private void SpawnObstacles(TrackLayout layout, float segmentLength)
    {
        float laneWidth = LaneSegmentPrefab.transform.localScale.x;

        foreach (RollObstacle obstacle in layout.Obstacles)
        {
            float length = obstacle.LengthSteps * segmentLength;
            Vector3 pos = TrackPosition(obstacle.StartStep * segmentLength + length / 2f, obstacle.Lane)
                          + Vector3.up * ObstacleHeight;
            GameObject obstacleObject = Instantiate(RollObstaclePrefab, pos, TrackRotation(obstacle.StartStep * segmentLength), TrackParent);
            obstacleObject.transform.localScale = new Vector3(laneWidth, obstacleObject.transform.localScale.y, length);
        }
    }
    
    private void SpawnCheckpoints()
    {
        float laneWidth = LaneSegmentPrefab.transform.localScale.x;

        foreach (double time in ChartLoader.Checkpoints)
        {
            Vector3 pos = TrackPosition((float)(time * Player.PlayerSpeed), 1);
            pos.y = CheckpointPrefab.transform.position.y;
            GameObject marker = Instantiate(CheckpointPrefab, pos, TrackRotation((float)(time * Player.PlayerSpeed)), TrackParent);
            marker.transform.localScale = new Vector3(laneWidth * 3f, marker.transform.localScale.y, marker.transform.localScale.z);
        }
    }
    
    private void SpawnInsetSegments(TrackLayout layout)
    {
        Vector3 prefabScale = LaneSegmentPrefab.transform.localScale;
        List<InsetSegment> segments = new List<InsetSegment>(layout.InsetSegments);
        segments.AddRange(layout.LaneChangeSegments);

        foreach (InsetSegment inset in segments)
        {
            Vector3 pos = TrackPosition(inset.StartDistance + inset.Length / 2f, inset.Lane);
            GameObject segment = Instantiate(LaneSegmentPrefab, pos, TrackRotation(inset.StartDistance), TrackParent);

            segment.transform.localScale = new Vector3(prefabScale.x, prefabScale.y, inset.Length);
            segment.name = $"Inset_Lane{inset.Lane}_{inset.Length:F2}";
            segment.GetComponentInChildren<Renderer>().sharedMaterial = (inset.Lane & 1) == 0 ? LaneMaterialA : LaneMaterialB;
        }
    }
    
    private void SpawnTurnPads(TrackLayout layout, float segmentLength)
    {
        Vector3 prefabScale = LaneSegmentPrefab.transform.localScale;
        foreach (TurnPad pad in layout.TurnPads)
        {
            Vector3 right = TrackPath.RightOf(pad.Heading);
            for (int row = -1; row <= 1; row++)
            {
                for (int lane = 0; lane < 3; lane++)
                {
                    Vector3 pos = pad.Center + pad.Heading * (row * segmentLength) + right * ((lane - 1) * LaneWidth) + LaneOffset;
                    GameObject tile = Instantiate(LaneSegmentPrefab, pos, Quaternion.LookRotation(pad.Heading), TrackParent);
                    
                    tile.transform.localScale = new Vector3(prefabScale.x, prefabScale.y, segmentLength);
                    tile.name = $"Pad_{row}_Lane{lane}";
                    tile.GetComponentInChildren<Renderer>().sharedMaterial =
                        ((row + lane) & 1) == 0 ? LaneMaterialA : LaneMaterialB;
                }
            }
        }
    }
    
    private Vector3 TrackPosition(float distance, int lane)
    {
        double time = distance / SegmentSize * SecondsPerStep;
        return TrackPath.GetPosition(time) + TrackPath.RightOf(TrackPath.GetHeading(time)) * ((lane - 1) * LaneWidth) + LaneOffset;
    }

    private Quaternion TrackRotation(float distance) =>
        Quaternion.LookRotation(TrackPath.GetHeading(distance / SegmentSize * SecondsPerStep));


    private static void ClearChildren(Transform parent)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
            DestroyImmediate(parent.GetChild(i).gameObject);
    }

    public float GetRequiredSpeed()
    {
        return RequiredSpeed;
    }
    
    public TrackPath GetPath() => TrackPath;
}