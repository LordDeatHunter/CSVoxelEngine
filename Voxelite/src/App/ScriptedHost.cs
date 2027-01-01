using System.IO;
using VoxelEngine.Saves;
using VoxelEngine.UI.Menus;

namespace VoxelEngine.App;

/// <summary>The throwaway world a <c>"hosted"</c> scenario hosts: the default seed, in the temp folder, made fresh every
/// run, so no scripted run ever writes to a saved world. Only the last run's folder is left behind.</summary>
internal static class ScriptedHost
{
    internal static HostTarget NewTarget()
    {
        var store = new WorldStore(Path.Combine(Path.GetTempPath(), "CSVoxelEngine-scripted-host"));
        foreach (var old in store.List()) store.Delete(old);
        return new HostTarget(store.Create("Scripted", WorldSeed.Default), Port: 0, Upnp: false);
    }
}
