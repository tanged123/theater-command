using System.Collections.Generic;
using HarmonyLib;
using RoadPathfinding;

namespace GroundControlRts;

/// <summary>
/// Finds the shortest way along the roads with a priority queue. The game sorts every road junction of the map again
/// at each step of its search, which takes 6 to 7 ms for one order on a large map; an army that marches gets dozens.
/// </summary>
/// <remarks>
/// Same rules and same answers as <see cref="RoadPathfinder.TryPathfind"/>. Only where two ways are equally long may
/// it take the other one, which the game's own sort leaves open too.
/// </remarks>
internal static class CommanderRoadSearch
{
    /// <summary>Junctions to look at next, nearest first. A junction is in it once for each time a shorter way to it turned up.</summary>
    private static readonly List<(float Distance, Node Node)> Open = new();

    /// <summary>Marks the shortest way from one junction to another in the junctions themselves, as the game does.</summary>
    /// <param name="from">Where it starts. Every junction's search data has been cleared before.</param>
    /// <param name="to">Where it ends.</param>
    /// <returns>False when no road leads there.</returns>
    internal static bool TrySearch(Node from, Node to)
    {
        Open.Clear();
        from.dist = 0f;
        Push(0f, from);
        while (Open.Count > 0)
        {
            (float distance, Node node) = Pop();
            if (distance > node.dist)
            {
                continue;
            }

            if (ReferenceEquals(node, to))
            {
                Open.Clear();
                return true;
            }

            foreach (KeyValuePair<Road, Node> connection in node.connectionsLookup)
            {
                Node next = connection.Value;
                float through = distance + connection.Key.length;
                if (through < next.dist)
                {
                    next.dist = through;
                    next.parent = node;
                    Push(through, next);
                }
            }
        }

        return false;
    }

    /// <summary>The junction to leave from or arrive at: an end of the road the place lies on, or the nearest one.</summary>
    /// <param name="network">The map's roads.</param>
    /// <param name="place">The place.</param>
    /// <param name="road">The road it lies on, if any.</param>
    private static Node? FindJunction(RoadNetwork network, GlobalPosition place, out Road? road)
    {
        if (network.TryGetRoadOn(place, out road))
        {
            return FastMath.SquareDistance(place, road.startNode.position) < FastMath.SquareDistance(place, road.endNode.position)
                ? road.startNode
                : road.endNode;
        }

        return RoadPathfinder.TryFindNearestNode(network, place, out Node nearest) ? nearest : null;
    }

    /// <summary>How far a place is from the road it lies on, or from the junction when it lies on none.</summary>
    private static float DistanceToRoad(GlobalPosition place, Road? road, Node junction)
    {
        if (road == null)
        {
            return FastMath.Distance(junction.position, place);
        }

        float nearest = float.MaxValue;
        for (int i = 0; i < road.points.Count; i++)
        {
            if (FastMath.InRange(road.points[i], place, nearest))
            {
                nearest = FastMath.Distance(road.points[i], place);
            }
        }

        return nearest;
    }

    private static void Push(float distance, Node node)
    {
        int child = Open.Count;
        Open.Add((distance, node));
        while (child > 0)
        {
            int parent = (child - 1) / 2;
            if (Open[parent].Distance <= distance)
            {
                break;
            }

            Open[child] = Open[parent];
            child = parent;
        }

        Open[child] = (distance, node);
    }

    private static (float Distance, Node Node) Pop()
    {
        (float Distance, Node Node) first = Open[0];
        int last = Open.Count - 1;
        (float Distance, Node Node) moved = Open[last];
        Open.RemoveAt(last);
        int hole = 0;
        while (true)
        {
            int child = (2 * hole) + 1;
            if (child >= last)
            {
                break;
            }

            if (child + 1 < last && Open[child + 1].Distance < Open[child].Distance)
            {
                child++;
            }

            if (Open[child].Distance >= moved.Distance)
            {
                break;
            }

            Open[hole] = Open[child];
            hole = child;
        }

        if (last > 0)
        {
            Open[hole] = moved;
        }

        return first;
    }

    /// <summary>Takes the place of the game's search, for vehicles, convoys and ships alike.</summary>
    [HarmonyPatch(typeof(RoadPathfinder), nameof(RoadPathfinder.TryPathfind))]
    internal static class SearchPatch
    {
        private static bool Prefix(
            RoadNetwork network,
            GlobalPosition startPos,
            GlobalPosition targetPos,
            List<Node> results,
            ref RoadPathfinder.PathfindResult result)
        {
            if (network == null || network.roads.Count == 0
                || FindJunction(network, startPos, out _) is not Node from
                || FindJunction(network, targetPos, out Road? targetRoad) is not Node to)
            {
                return true;
            }

            if (FastMath.InRange(startPos, targetPos, DistanceToRoad(targetPos, targetRoad, to)))
            {
                result = RoadPathfinder.PathfindResult.NoRoadNearTarget;
                return false;
            }

            network.ClearPathfindingData();
            bool found = TrySearch(from, to);
            results.Clear();
            result = found ? RoadPathfinder.PathfindResult.Success : RoadPathfinder.PathfindResult.NoConnection;
            for (Node? node = found ? to : null; node != null; node = node.parent)
            {
                results.Add(node);
            }

            results.Reverse();
            return false;
        }
    }
}
