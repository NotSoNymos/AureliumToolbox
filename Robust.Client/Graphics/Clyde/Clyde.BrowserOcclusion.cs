#if FERRITE_BROWSER
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Robust.Shared.Physics;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Robust.Client.Graphics.Clyde;

internal partial class Clyde
{
    // One entry for the last upload, not per viewport: all viewports share the mask and depth buffers.
    private readonly List<Vector2> _lastOcclusionPolygon = new();
    private readonly List<(Matrix3x2 Transform, int Length, byte Mask, bool Included)> _lastOcclusionInputs = new();
    private int _lastOcclusionLimit = -1;
    private Vector2 _lastOcclusionEye;
    private readonly List<Vector4> _exposedBoundary = new();

    private void UpdateVisibleBoundary(Vector2 eye)
    {
        _occluderVisibleBoundaryVertices.Clear();
        foreach (var edge in _exposedBoundary)
        {
            if (!EdgeFacesPoint(edge, eye))
                continue;
            _occluderVisibleBoundaryVertices.Add(OccluderVertexKey.From(new Vector2(edge.X, edge.Y)));
            _occluderVisibleBoundaryVertices.Add(OccluderVertexKey.From(new Vector2(edge.Z, edge.W)));
        }
    }

    private bool CanReuseOcclusion(MapId map, Box2 bounds, EntityQuery<TransformComponent> xforms)
    {
        if (_lastOcclusionLimit != _maxOccluders)
            return false;

        // The broad phase may return different candidates even for identical camera bounds. Compare
        // every enabled polygon in traversal order, including neighbours that only affect corner rules.
        var query = bounds.Enlarged(SharedOccluderNeighbourQueryPadding);
        _occluderTrees.Clear();
        _occluderSystem.GetIntersectingTrees(map, query, ref _occluderTrees);
        var index = 0;
        var offset = 0;
        var match = true;
        foreach (var (uid, comp) in _occluderTrees)
        {
            var local = _transformSystem.GetInvWorldMatrix(uid, xforms).TransformBox(query);
            comp.Tree.QueryAabb((in ComponentTreeEntry<OccluderComponent> entry) =>
            {
                var (occluder, transform) = entry;
                var polygon = occluder.Polygon;
                if (!occluder.Enabled || polygon.Length < 3)
                    return true;
                if (index >= _lastOcclusionInputs.Count)
                    return match = false;

                var previous = _lastOcclusionInputs[index++];
                var world = _transformSystem.GetWorldMatrix(transform, xforms);
                if (previous.Mask != occluder.OccludingEdges || previous.Length != polygon.Length ||
                    previous.Transform != world ||
                    previous.Included != world.TransformBox(occluder.LocalBounds).Intersects(bounds) ||
                    !polygon.SequenceEqual(CollectionsMarshal.AsSpan(_lastOcclusionPolygon).Slice(offset, polygon.Length)))
                    return match = false;

                offset += polygon.Length;
                return true;
            }, local);
            if (!match)
                return false;
        }
        return index == _lastOcclusionInputs.Count;
    }
}
#endif
