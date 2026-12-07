using System.Collections.Generic;
using UnityEngine;

public abstract class BaseDie : BaseEntity
{
    public abstract int SideCount { get; }
    public List<Collider> allColliders = new List<Collider>();
}
