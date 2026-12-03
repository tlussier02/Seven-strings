using System.Collections.Generic;
using UnityEngine;

public class TrackPath
{
    public readonly float SegmentSize;
    public readonly double SecondsPerStep;
    
    private readonly int FirstStep;
    private readonly List<Vector3> Centers = new List<Vector3>();
    private readonly List<Vector3> Headings = new List<Vector3>();

    public TrackPath(Vector3 origin, Vector3 forward, float segmentSize, double secondsPerStep, int firstStep, int totalSteps, Dictionary<int, InputType> turns)
    {
        SegmentSize = segmentSize;
        SecondsPerStep = secondsPerStep;
        FirstStep = firstStep;

        for (int s = firstStep; s < 0; s++)
        {
            Centers.Add(origin + forward * (s * segmentSize));
            Headings.Add(forward);
        }

        Vector3 position = origin;
        Vector3 heading = forward;
        for (int s = 0; s < totalSteps; s++)
        {
            if (turns.TryGetValue(s, out InputType direction))
                heading = Quaternion.AngleAxis(direction == InputType.Right ? 90f : -90f, Vector3.up) * heading;
            
            Centers.Add(position);
            Headings.Add(heading);
            position += heading * segmentSize;
        }
    }

    public Vector3 CenterAt(int step)
    {
        return Centers[Mathf.Clamp(step - FirstStep, 0, Centers.Count - 1)];
    }

    public Vector3 HeadingAt(int step)
    {
        return Headings[Mathf.Clamp(step - FirstStep, 0, Headings.Count - 1)];
    }
    
    public static Vector3 RightOf(Vector3 heading)
    {
        return Vector3.Cross(Vector3.up, heading);
    }

    public Vector3 GetPosition(double time)
    {
        double stepF = time / SecondsPerStep;
        int step = Mathf.Clamp((int)System.Math.Floor(stepF), FirstStep, FirstStep + Centers.Count - 1);
        Vector3 position = CenterAt(step) + HeadingAt(step) * (float)((stepF - step) * SegmentSize);
        return position;
    }

    public Vector3 GetHeading(double time)
    {
        return HeadingAt((int)System.Math.Floor(time / SecondsPerStep));
    }
}
