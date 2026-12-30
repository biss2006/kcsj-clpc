using System;
using System.Collections.Generic;
using System.Linq;
using kcsj.I18n;
using kcsj.Models;

namespace kcsj.Services;

public sealed class NetworkTopology
{
    private readonly record struct Edge(string Other, int ObservationIndex, double HeightDelta);

    public Dictionary<string, double> KnownElevations { get; }
    public List<string> UnknownNames { get; }
    public Dictionary<string, int> UnknownIndex { get; }
    public HashSet<string> AllPointNames { get; }
    public HashSet<string> UnconnectedPoints { get; }
    public List<LoopClosureResult> LoopClosures { get; }
    public List<KnownPointClosureResult> KnownPointClosures { get; }

    private NetworkTopology(
        Dictionary<string, double> knownElevations,
        List<string> unknownNames,
        Dictionary<string, int> unknownIndex,
        HashSet<string> allPointNames,
        HashSet<string> unconnectedPoints,
        List<LoopClosureResult> loopClosures,
        List<KnownPointClosureResult> knownPointClosures)
    {
        KnownElevations = knownElevations;
        UnknownNames = unknownNames;
        UnknownIndex = unknownIndex;
        AllPointNames = allPointNames;
        UnconnectedPoints = unconnectedPoints;
        LoopClosures = loopClosures;
        KnownPointClosures = knownPointClosures;
    }

    public static NetworkTopology Build(
        IReadOnlyList<KnownPoint> knownPoints,
        IReadOnlyList<Observation> observations)
    {
        Dictionary<string, double> knownElevations = new(StringComparer.OrdinalIgnoreCase);

        foreach (KnownPoint point in knownPoints)
        {
            string name = point.Name.Trim();
            if (!knownElevations.TryAdd(name, point.Elevation))
            {
                throw new ArgumentException(
                    Localization.Format("Error_DuplicateKnownPoint", name));
            }
        }

        HashSet<string> allPointNames = new(StringComparer.OrdinalIgnoreCase);
        foreach (string name in knownElevations.Keys)
        {
            allPointNames.Add(name);
        }

        foreach (Observation observation in observations)
        {
            allPointNames.Add(observation.FromPoint.Trim());
            allPointNames.Add(observation.ToPoint.Trim());
        }

        Dictionary<string, List<Edge>> adjacency = new(StringComparer.OrdinalIgnoreCase);
        foreach (string name in allPointNames)
        {
            adjacency[name] = [];
        }

        for (int i = 0; i < observations.Count; i++)
        {
            Observation observation = observations[i];
            string from = observation.FromPoint.Trim();
            string to = observation.ToPoint.Trim();

            adjacency[from].Add(new Edge(to, i, observation.HeightDiff));
            adjacency[to].Add(new Edge(from, i, -observation.HeightDiff));
        }

        List<List<string>> components = GetConnectedComponents(allPointNames, adjacency);
        Dictionary<string, string?> parent = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, int> parentEdge = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, int> depth = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, double> treeHeight = new(StringComparer.OrdinalIgnoreCase);
        HashSet<int> treeEdges = [];
        HashSet<string> unconnectedPoints = new(StringComparer.OrdinalIgnoreCase);
        List<LoopClosureResult> loopClosures = [];
        List<KnownPointClosureResult> knownPointClosures = [];

        foreach (List<string> component in components)
        {
            List<string> sortedComponent = component
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            string? knownRoot = sortedComponent.FirstOrDefault(knownElevations.ContainsKey);
            string root = knownRoot ?? sortedComponent[0];

            Queue<string> queue = new();
            HashSet<string> visited = new(StringComparer.OrdinalIgnoreCase);
            visited.Add(root);
            parent[root] = null;
            depth[root] = 0;
            treeHeight[root] = 0;
            queue.Enqueue(root);

            while (queue.Count > 0)
            {
                string current = queue.Dequeue();

                foreach (Edge edge in adjacency[current].OrderBy(item => item.ObservationIndex))
                {
                    if (visited.Contains(edge.Other))
                    {
                        continue;
                    }

                    visited.Add(edge.Other);
                    parent[edge.Other] = current;
                    parentEdge[edge.Other] = edge.ObservationIndex;
                    depth[edge.Other] = depth[current] + 1;
                    treeHeight[edge.Other] = treeHeight[current] + edge.HeightDelta;
                    treeEdges.Add(edge.ObservationIndex);
                    queue.Enqueue(edge.Other);
                }
            }

            if (knownRoot is null)
            {
                foreach (string name in sortedComponent)
                {
                    unconnectedPoints.Add(name);
                }
            }
            else
            {
                foreach (string knownName in sortedComponent.Where(knownElevations.ContainsKey))
                {
                    if (string.Equals(knownName, knownRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    double observedDifference = treeHeight[knownName] - treeHeight[knownRoot];
                    double knownDifference = knownElevations[knownName] - knownElevations[knownRoot];
                    double misclosure = observedDifference - knownDifference;
                    List<int> routeIndices = GetTreePathEdges(
                        knownName, knownRoot, parent, parentEdge, depth);
                    double routeDistance = routeIndices.Sum(index => observations[index].Distance);

                    knownPointClosures.Add(
                        new KnownPointClosureResult(
                            knownRoot,
                            knownName,
                            observedDifference,
                            knownDifference,
                            misclosure,
                            routeDistance,
                            routeIndices.OrderBy(index => index).ToList()));
                }
            }
        }

        for (int i = 0; i < observations.Count; i++)
        {
            if (treeEdges.Contains(i))
            {
                continue;
            }

            Observation observation = observations[i];
            string from = observation.FromPoint.Trim();
            string to = observation.ToPoint.Trim();
            double predictedDifference = treeHeight[to] - treeHeight[from];
            double misclosure = predictedDifference - observation.HeightDiff;

            List<int> pathIndices = GetTreePathEdges(from, to, parent, parentEdge, depth);
            List<int> cycleIndices = pathIndices
                .Append(i)
                .Distinct()
                .OrderBy(index => index)
                .ToList();
            double totalDistance = cycleIndices.Sum(index => observations[index].Distance);

            loopClosures.Add(new LoopClosureResult(cycleIndices, misclosure, totalDistance));
        }

        List<string> unknownNames = allPointNames
            .Where(name => !knownElevations.ContainsKey(name))
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        Dictionary<string, int> unknownIndex = new(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < unknownNames.Count; i++)
        {
            unknownIndex[unknownNames[i]] = i;
        }

        return new NetworkTopology(
            knownElevations,
            unknownNames,
            unknownIndex,
            allPointNames,
            unconnectedPoints,
            loopClosures,
            knownPointClosures);
    }

    private static List<List<string>> GetConnectedComponents(
        HashSet<string> allPointNames,
        Dictionary<string, List<Edge>> adjacency)
    {
        List<List<string>> components = [];
        HashSet<string> visited = new(StringComparer.OrdinalIgnoreCase);

        foreach (string start in allPointNames.OrderBy(name => name, StringComparer.OrdinalIgnoreCase))
        {
            if (visited.Contains(start))
            {
                continue;
            }

            List<string> component = [];
            Queue<string> queue = new();
            visited.Add(start);
            queue.Enqueue(start);

            while (queue.Count > 0)
            {
                string current = queue.Dequeue();
                component.Add(current);

                foreach (Edge edge in adjacency[current])
                {
                    if (visited.Add(edge.Other))
                    {
                        queue.Enqueue(edge.Other);
                    }
                }
            }

            components.Add(component);
        }

        return components;
    }

    private static List<int> GetTreePathEdges(
        string from,
        string to,
        Dictionary<string, string?> parent,
        Dictionary<string, int> parentEdge,
        Dictionary<string, int> depth)
    {
        List<int> edges = [];
        string currentFrom = from;
        string currentTo = to;

        while (depth[currentFrom] > depth[currentTo])
        {
            edges.Add(parentEdge[currentFrom]);
            currentFrom = parent[currentFrom]!;
        }

        while (depth[currentTo] > depth[currentFrom])
        {
            edges.Add(parentEdge[currentTo]);
            currentTo = parent[currentTo]!;
        }

        while (!string.Equals(currentFrom, currentTo, StringComparison.OrdinalIgnoreCase))
        {
            edges.Add(parentEdge[currentFrom]);
            currentFrom = parent[currentFrom]!;
            edges.Add(parentEdge[currentTo]);
            currentTo = parent[currentTo]!;
        }

        return edges;
    }
}
