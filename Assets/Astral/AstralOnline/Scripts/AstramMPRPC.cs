using System;
using System.Collections.Generic;

[AttributeUsage(AttributeTargets.Method)]
public class AstralMPRPC : Attribute
{
    public List<ulong> Targets { get; }
    public AstralMPRPC(ulong[] ids) => Targets = new List<ulong>(ids);
}