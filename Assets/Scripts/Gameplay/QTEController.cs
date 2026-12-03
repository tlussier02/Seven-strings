using System;
using System.Collections.Generic;
using UnityEngine;

public enum GameplayState 
{ 
    Normal, 
    Qte
}

public class QteController : MonoBehaviour
{
    public GameplayState State { get; private set; } = GameplayState.Normal;
    public event Action<QteRegion> OnQteStarted;
    public event Action<QteRegion> OnQteEnded;

    private List<QteRegion> QteRegions = new List<QteRegion>();
    private int Current;

    public void SetRegions(List<QteRegion> qteRegions)
    {
        QteRegions = qteRegions;
        Current = 0;
        State = GameplayState.Normal;
    }

    public void Seek(double songTime)
    {
        State = GameplayState.Normal;
        Current = QteRegions.FindIndex(r => r.EndTime > songTime);
        
        if (Current < 0)
            Current = QteRegions.Count;
    }

    public void Tick(double receptor)
    {
        if (Current >= QteRegions.Count)
            return;
        
        QteRegion region = QteRegions[Current];

        if (State == GameplayState.Normal)
        {
            if (receptor >= region.EndTime)
                Current++;
            else if (receptor >= region.StartTime)
            {
                State = GameplayState.Qte;
                OnQteStarted?.Invoke(region);
            }
        }
        else if (receptor >= region.EndTime)
        {
            State = GameplayState.Normal;
            Current++;
            OnQteEnded?.Invoke(region);
        }
    }
}