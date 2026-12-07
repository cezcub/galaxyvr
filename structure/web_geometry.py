"""
Cosmic-web geometry from the T-web classification, for display.

The T-web gives one class per 4.6 Mpc voxel. Drawn directly, that is a
field of coloured cubes. This module turns the classes into the shapes
they describe:

- Knots: each connected knot region becomes one node, at its
  density-weighted centre, with the radius of a sphere of equal volume.
- Filaments: the filament + knot region is thinned to its 1-voxel
  skeleton (the filament spines) and traced into polylines; side
  branches shorter than ~18 Mpc are pruned and the lines smoothed. Each vertex carries the local
  filament radius (distance to the region's edge) and density.
- Sheets: the boundary of the non-void region, a triangle mesh from
  marching cubes on a smoothed indicator. Voids show as the empty
  bubbles these walls enclose.

Everything is restricted to the survey mask, eroded by one voxel so the
survey edge doesn't produce false structure. All coordinates returned
here are fractional voxel indices [ix, iy, iz] (voxel centres at
integers); exporters convert them to Mpc and Unity space.
"""

from dataclasses import dataclass

import numpy as np
from scipy import ndimage

VOID, SHEET, FILAMENT, KNOT, OUTSIDE = 0, 1, 2, 3, 4

NEIGHBOURS_26 = np.array(
    [(i, j, k)
     for i in (-1, 0, 1) for j in (-1, 0, 1) for k in (-1, 0, 1)
     if (i, j, k) != (0, 0, 0)],
    dtype=np.int64,
)


@dataclass
class Knots:
    positions: np.ndarray   # (N, 3) voxel index units
    radii: np.ndarray       # (N,) voxels
    peak_delta: np.ndarray  # (N,)


@dataclass
class Filaments:
    positions: np.ndarray   # (V, 3) voxel index units
    radii: np.ndarray       # (V,) voxels
    delta: np.ndarray       # (V,)
    segments: np.ndarray    # (S, 2) vertex indices


@dataclass
class Sheets:
    positions: np.ndarray   # (V, 3) voxel index units
    normals: np.ndarray     # (V, 3) unit, in index space
    triangles: np.ndarray   # (T, 3) vertex indices


def survey_interior(mask, erosion=1):
    """Survey mask shrunk by `erosion` voxels."""
    mask = np.asarray(mask, dtype=bool)
    return ndimage.binary_erosion(mask, iterations=erosion) if erosion > 0 else mask


def extract_knots(classes, delta, interior):
    """One node per 26-connected knot region."""
    knot = (classes == KNOT) & interior
    labels, count = ndimage.label(knot, structure=np.ones((3, 3, 3)))

    if count == 0:
        empty = np.zeros(0)
        return Knots(np.zeros((0, 3)), empty, empty)

    index = np.arange(1, count + 1)
    weight = np.clip(1.0 + delta, 1e-3, None) * knot

    positions = np.array(ndimage.center_of_mass(weight, labels, index))
    voxels = ndimage.sum_labels(knot, labels, index)
    peak = ndimage.maximum(delta, labels, index)

    radii = np.cbrt(3.0 * voxels / (4.0 * np.pi))

    return Knots(positions.astype(np.float64), radii.astype(np.float64), np.asarray(peak, dtype=np.float64))


def skeleton_tree(skeleton):
    """
    Skeleton voxels as a graph (26-neighbours, edges weighted by length),
    reduced to a minimum spanning forest. A 26-connected skeleton has
    small cycles wherever it bends; the spanning forest removes them, so
    junctions (degree 3+) are real branch points.

    Returns (coords, adjacency): voxel coordinates (N, 3) and, for each
    voxel, the list of its tree neighbours.
    """
    from scipy.sparse import coo_matrix
    from scipy.sparse.csgraph import minimum_spanning_tree

    coords = np.argwhere(skeleton)
    n = len(coords)

    if n == 0:
        return coords, []

    lookup = -np.ones(skeleton.shape, dtype=np.int64)
    lookup[tuple(coords.T)] = np.arange(n)
    shape = np.array(skeleton.shape)

    rows, cols, weights = [], [], []

    for offset in NEIGHBOURS_26:
        # Each undirected edge once.
        if tuple(offset) <= (0, 0, 0):
            continue
        other = coords + offset
        ok = np.all((other >= 0) & (other < shape), axis=1)
        ids = np.full(n, -1)
        ids[ok] = lookup[tuple(other[ok].T)]
        found = ids >= 0
        rows.append(np.flatnonzero(found))
        cols.append(ids[found])
        weights.append(np.full(found.sum(), np.linalg.norm(offset)))

    graph = coo_matrix(
        (np.concatenate(weights), (np.concatenate(rows), np.concatenate(cols))), shape=(n, n)
    )
    tree = minimum_spanning_tree(graph).tocoo()

    adjacency = [[] for _ in range(n)]
    for i, j in zip(tree.row, tree.col):
        adjacency[i].append(int(j))
        adjacency[j].append(int(i))

    return coords, adjacency


def tree_branches(adjacency):
    """
    Split a forest into branches: vertex chains between junctions
    (degree 3+) and ends (degree 1). Isolated vertices are dropped.
    """
    degree = np.array([len(a) for a in adjacency])
    is_node = degree != 2
    seen = set()
    branches = []

    for start in np.flatnonzero(is_node & (degree > 0)):
        for nxt in adjacency[start]:
            if (start, nxt) in seen:
                continue
            chain = [int(start), int(nxt)]
            previous, current = start, nxt
            while not is_node[current]:
                following = adjacency[current][0] if adjacency[current][0] != previous else adjacency[current][1]
                previous, current = current, following
                chain.append(int(current))
            seen.add((chain[-1], chain[-2]))
            seen.add((chain[0], chain[1]))
            branches.append(chain)

    return branches


def prune_spurs(adjacency, spur_voxels, rounds=3):
    """
    Remove leaf branches (one free end) shorter than `spur_voxels`,
    repeatedly, so short side twigs don't clutter the filament network.
    Works on a copy of the forest's adjacency.
    """
    adjacency = [list(a) for a in adjacency]

    for _ in range(rounds):
        degree = [len(a) for a in adjacency]
        removed = False

        for chain in tree_branches(adjacency):
            ends = (degree[chain[0]], degree[chain[-1]])
            leaf = (ends[0] == 1) != (ends[1] == 1)   # exactly one free end

            if not leaf or len(chain) - 1 >= spur_voxels:
                continue

            # Drop everything except the junction end.
            junction_first = ends[0] != 1
            drop = chain[1:] if junction_first else chain[:-1]
            keep_end = chain[0] if junction_first else chain[-1]
            neighbour = chain[1] if junction_first else chain[-2]

            if neighbour in adjacency[keep_end]:
                adjacency[keep_end].remove(neighbour)
            for v in drop:
                adjacency[v] = []
            removed = True

        if not removed:
            break

    return adjacency


def _smooth_chain(points, passes=2):
    """Moving-average smoothing that keeps both ends fixed."""
    points = points.astype(np.float64)
    for _ in range(passes):
        if len(points) < 3:
            break
        inner = (points[:-2] + 2.0 * points[1:-1] + points[2:]) / 4.0
        points = np.vstack([points[:1], inner, points[-1:]])
    return points


def extract_filaments(classes, delta, interior, spur_voxels=4, min_branch_voxels=4, smoothing_passes=3):
    """
    Filament spines: skeleton of the filament + knot region, as a tree of
    smoothed polylines. Side twigs under `spur_voxels` (4 voxels = 18 Mpc)
    and isolated pieces under `min_branch_voxels` are removed.
    """
    from skimage.morphology import skeletonize

    region = (classes >= FILAMENT) & (classes <= KNOT) & interior

    empty = Filaments(np.zeros((0, 3)), np.zeros(0), np.zeros(0), np.zeros((0, 2), dtype=np.int64))

    if not region.any():
        return empty

    # Crop to the region plus a one-voxel border, so the distance
    # transform sees the region's edge everywhere.
    lo = np.maximum(np.argwhere(region).min(axis=0) - 1, 0)
    hi = np.minimum(np.argwhere(region).max(axis=0) + 2, region.shape)
    crop = tuple(slice(a, b) for a, b in zip(lo, hi))

    skeleton = skeletonize(region[crop]).astype(bool)
    thickness = ndimage.distance_transform_edt(region[crop])

    coords, adjacency = skeleton_tree(skeleton)
    adjacency = prune_spurs(adjacency, spur_voxels)
    degree = [len(a) for a in adjacency]

    positions, radii, deltas, segments = [], [], [], []
    count = 0

    for chain in tree_branches(adjacency):
        free_ends = (degree[chain[0]] == 1) + (degree[chain[-1]] == 1)

        if free_ends == 2 and len(chain) < min_branch_voxels:
            continue

        voxels = coords[chain]
        points = _smooth_chain(voxels, smoothing_passes) + lo

        positions.append(points)
        radii.append(thickness[tuple(voxels.T)])
        deltas.append(delta[crop][tuple(voxels.T)])

        index = np.arange(count, count + len(points))
        segments.append(np.stack([index[:-1], index[1:]], axis=1))
        count += len(points)

    if not positions:
        return empty

    return Filaments(
        np.vstack(positions),
        np.concatenate(radii).astype(np.float64),
        np.concatenate(deltas).astype(np.float64),
        np.vstack(segments).astype(np.int64),
    )


def extract_sheets(classes, interior, smoothing_voxels=1.0, step=2, smoothing_iterations=10):
    """
    Walls around the voids: iso-surface (level 0.5) of the smoothed
    non-void indicator, inside the survey. `step` > 1 coarsens the mesh;
    Taubin smoothing then removes the marching-cubes facets.
    """
    from skimage.measure import marching_cubes

    walls = ((classes >= SHEET) & (classes <= KNOT)).astype(np.float32)
    indicator = ndimage.gaussian_filter(walls, smoothing_voxels)

    if not interior.any():
        return Sheets(np.zeros((0, 3)), np.zeros((0, 3)), np.zeros((0, 3), dtype=np.int64))

    lo = np.argwhere(interior).min(axis=0)
    hi = np.argwhere(interior).max(axis=0) + 1
    crop = tuple(slice(a, b) for a, b in zip(lo, hi))

    values = indicator[crop]

    if values.min() >= 0.5 or values.max() <= 0.5:
        return Sheets(np.zeros((0, 3)), np.zeros((0, 3)), np.zeros((0, 3), dtype=np.int64))

    vertices, faces, _, _ = marching_cubes(
        values, level=0.5, step_size=step, mask=interior[crop], allow_degenerate=False
    )

    vertices = taubin_smooth(vertices.astype(np.float64), faces, smoothing_iterations)
    normals = vertex_normals(vertices, faces)

    return Sheets(vertices + lo, normals, faces.astype(np.int64))


def _vertex_adjacency(vertex_count, faces):
    """Row-normalised vertex adjacency (each row averages the neighbours)."""
    from scipy.sparse import coo_matrix, diags

    edges = np.concatenate([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 0]]])
    edges = np.concatenate([edges, edges[:, ::-1]])
    adjacency = coo_matrix(
        (np.ones(len(edges)), (edges[:, 0], edges[:, 1])), shape=(vertex_count, vertex_count)
    ).tocsr()
    adjacency.data[:] = 1.0  # duplicate edges count once

    degree = np.asarray(adjacency.sum(axis=1)).ravel()
    return diags(1.0 / np.maximum(degree, 1.0)) @ adjacency


def taubin_smooth(vertices, faces, iterations=10, shrink=0.5, inflate=-0.53):
    """
    Taubin smoothing: alternating shrink and inflate Laplacian steps
    remove the staircase facets of marching cubes without shrinking the
    surface overall.
    """
    if iterations <= 0 or len(faces) == 0:
        return vertices

    average = _vertex_adjacency(len(vertices), faces)
    smoothed = vertices.copy()

    for _ in range(iterations):
        smoothed += shrink * (average @ smoothed - smoothed)
        smoothed += inflate * (average @ smoothed - smoothed)

    return smoothed


def vertex_normals(vertices, faces):
    """Area-weighted unit vertex normals."""
    face_normals = np.cross(
        vertices[faces[:, 1]] - vertices[faces[:, 0]],
        vertices[faces[:, 2]] - vertices[faces[:, 0]],
    )

    normals = np.zeros_like(vertices)
    for corner in range(3):
        np.add.at(normals, faces[:, corner], face_normals)

    lengths = np.linalg.norm(normals, axis=1, keepdims=True)
    fallback = np.array([0.0, 0.0, 1.0])
    return np.where(lengths > 1e-12, normals / np.where(lengths > 1e-12, lengths, 1.0), fallback)
