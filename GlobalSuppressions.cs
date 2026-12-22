// This file is used by Code Analysis to maintain SuppressMessage
// attributes that are applied to this project.
// Project-level suppressions either have no target or are given
// a specific target and scoped to a namespace, type, member, etc.

using System.Diagnostics.CodeAnalysis;

[assembly: SuppressMessage("Minor Code Smell", "S1192:String literals should not be duplicated", Justification = "Entity mapping code repeats table and column names by design; extracting them into constants would separate the name from the mapping it belongs to", Scope = "namespace", Target = "~N:F1Server.Db.Entity")]
[assembly: SuppressMessage("Minor Code Smell", "S1192:String literals should not be duplicated", Justification = "The observability check reports the same setting names in several branches; naming each one at the point where it is reported keeps the log messages readable", Scope = "member", Target = "~M:F1Server.Program.CheckObservability(System.IServiceProvider)")]
[assembly: SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "The test namespace mirrors the production namespace F1Server.Shared of the types under test, so it is renamed or kept together with that namespace, which #714 decides", Scope = "namespace", Target = "~N:F1Server.Tests.Shared")]

// S1244 is scoped to the two namespaces that compare raw packet floats on purpose. Telemetry
// floats arrive as exact bit patterns from the game and are compared against the sentinel value
// the game itself sends (typically 0), not against a computed result, so no tolerance applies.
// Everywhere else the rule stays active, because there a floating point equality really is a bug.
[assembly: SuppressMessage("Major Bug", "S1244:Floating point numbers should not be tested for equality", Justification = "Packet data classes compare unmodified telemetry floats against the sentinel values sent by the game, never against a computed result, so an epsilon comparison would be wrong here", Scope = "namespaceanddescendants", Target = "~N:F1Server.Core.Packets.Data")]
[assembly: SuppressMessage("Major Bug", "S1244:Floating point numbers should not be tested for equality", Justification = "Processors compare telemetry floats that were carried through unchanged from the packet to detect whether the game reported a new value, which requires an exact comparison", Scope = "namespaceanddescendants", Target = "~N:F1Server.Service.Processors")]

// S110 is scoped to the packet data classes. Every game year is a class of its own that derives
// from the previous year and only declares what the new packet layout adds, so the inheritance
// depth grows by one with every supported game year. Cutting the chain to stay within the limit
// would force the next year to repeat all properties of the previous one again, which is exactly
// the duplication the hierarchy removes. Everywhere else the rule stays active.
[assembly: SuppressMessage("Major Code Smell", "S110:Inheritance tree of classes should not be too deep", Justification = "Each game year derives from the previous year and only adds the fields of its new packet layout, so the depth grows by one per supported game year; cutting the chain would reintroduce the duplicated properties of the previous year", Scope = "namespaceanddescendants", Target = "~N:F1Server.Core.Packets.Data")]

// S5122 flags the wildcard CORS policy configured here. It is accepted as-is: the API and the
// "/live" SignalR hub have no authentication and are already reachable directly by any client
// (see the Web API and hosting section of AGENTS.md), so CORS adds no real access control in this
// project - it only stops third-party webpages from making silent cross-origin requests on a
// visitor's behalf. The API and the Angular frontend also ship as two independently addressable
// Docker images (see docs/ARCHITECTURE.md), and each self-hosted deployment picks its own
// hostname/port, so a fixed trusted-origin allow-list cannot be hardcoded here.
[assembly: SuppressMessage("Vulnerability", "S5122:Restrict this CORS policy by trusted origins", Justification = "The API has no authentication and is already reachable directly by any client, so restricting CORS origins would not add real access control; the API and the Angular frontend also ship as separate Docker images with a self-chosen hostname per deployment, so no fixed origin allow-list can be hardcoded", Scope = "member", Target = "~M:F1Server.WebApi.WebHosting.AddCrossOriginRules(Microsoft.Extensions.DependencyInjection.IServiceCollection,System.Collections.Generic.IReadOnlyList{System.String})")]

// S5332 flags the plain "http://+:4812" URL binding. It only runs in the Development branch of
// StartWebHosting; the Production branch takes the other path and calls UseHsts()/
// UseHttpsRedirection() instead, so this binding never applies to a production deployment.
[assembly: SuppressMessage("Vulnerability", "S5332:Using clear-text protocols is security-sensitive", Justification = "The plain HTTP URL binding only executes in the Development branch of StartWebHosting for local convenience; the Production branch takes the other path and enforces HTTPS via UseHsts and UseHttpsRedirection", Scope = "member", Target = "~M:F1Server.WebApi.WebHosting.StartWebHosting(System.IServiceProvider)")]

// CA1822/S2325 flag the two public operations of FastestLapService because they touch no instance
// state. FastestLapController injects the service and calls these operations on the instance; making
// them static would require removing that injection, which is beyond this change.
[assembly: SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "FastestLapController injects the service and calls these operations on the instance; making them static would require removing that injection, which is beyond this change", Scope = "member", Target = "~M:F1Server.Service.FastestLaps.FastestLapService.GetFastestLapsOfTrackAsync(System.Int64)~System.Threading.Tasks.Task{System.Collections.Generic.List{F1Server.Data.ViewData.FastestLapOfTrackViewData}}")]
[assembly: SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "FastestLapController injects the service and calls these operations on the instance; making them static would require removing that injection, which is beyond this change", Scope = "member", Target = "~M:F1Server.Service.FastestLaps.FastestLapService.GetFastestLapDataOfSessionAsync(System.Int64)~System.Threading.Tasks.Task{F1Server.Data.ViewData.FastestLapSessionViewData}")]
[assembly: SuppressMessage("Major Code Smell", "S2325:Methods and properties that don't access instance data should be static", Justification = "FastestLapController injects the service and calls these operations on the instance; making them static would require removing that injection, which is beyond this change", Scope = "member", Target = "~M:F1Server.Service.FastestLaps.FastestLapService.GetFastestLapsOfTrackAsync(System.Int64)~System.Threading.Tasks.Task{System.Collections.Generic.List{F1Server.Data.ViewData.FastestLapOfTrackViewData}}")]
[assembly: SuppressMessage("Major Code Smell", "S2325:Methods and properties that don't access instance data should be static", Justification = "FastestLapController injects the service and calls these operations on the instance; making them static would require removing that injection, which is beyond this change", Scope = "member", Target = "~M:F1Server.Service.FastestLaps.FastestLapService.GetFastestLapDataOfSessionAsync(System.Int64)~System.Threading.Tasks.Task{F1Server.Data.ViewData.FastestLapSessionViewData}")]

// CA1822/S2325 flag the read operations of TrackService because they touch no instance state.
// TracksController injects the service and calls these operations on the instance; making them
// static would require removing that injection, which is beyond this change.
[assembly: SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "TracksController injects the service and calls these operations on the instance; making them static would require removing that injection, which is beyond this change", Scope = "member", Target = "~M:F1Server.Service.Tracks.TrackService.GetTracksAsync()~System.Threading.Tasks.Task{System.Collections.Generic.List{F1Server.Data.ViewData.TrackViewData}}")]
[assembly: SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "TracksController injects the service and calls these operations on the instance; making them static would require removing that injection, which is beyond this change", Scope = "member", Target = "~M:F1Server.Service.Tracks.TrackService.GetTrackAsync(System.Int64)~System.Threading.Tasks.Task{F1Server.Data.ViewData.TrackViewData}")]
[assembly: SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "TracksController injects the service and calls these operations on the instance; making them static would require removing that injection, which is beyond this change", Scope = "member", Target = "~M:F1Server.Service.Tracks.TrackService.GetTrackShapeAsync(System.Int64,System.Int64)~System.Threading.Tasks.Task{System.Collections.Generic.List{F1Server.Data.TrackShapePointData}}")]
[assembly: SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "TracksController injects the service and calls these operations on the instance; making them static would require removing that injection, which is beyond this change", Scope = "member", Target = "~M:F1Server.Service.Tracks.TrackService.GetLatestTrackShapeAsync(System.Int64)~System.Threading.Tasks.Task{System.Collections.Generic.List{F1Server.Data.TrackShapePointData}}")]
[assembly: SuppressMessage("Major Code Smell", "S2325:Methods and properties that don't access instance data should be static", Justification = "TracksController injects the service and calls these operations on the instance; making them static would require removing that injection, which is beyond this change", Scope = "member", Target = "~M:F1Server.Service.Tracks.TrackService.GetTrackShapeAsync(System.Int64,System.Int64)~System.Threading.Tasks.Task{System.Collections.Generic.List{F1Server.Data.TrackShapePointData}}")]
[assembly: SuppressMessage("Major Code Smell", "S2325:Methods and properties that don't access instance data should be static", Justification = "TracksController injects the service and calls these operations on the instance; making them static would require removing that injection, which is beyond this change", Scope = "member", Target = "~M:F1Server.Service.Tracks.TrackService.GetLatestTrackShapeAsync(System.Int64)~System.Threading.Tasks.Task{System.Collections.Generic.List{F1Server.Data.TrackShapePointData}}")]