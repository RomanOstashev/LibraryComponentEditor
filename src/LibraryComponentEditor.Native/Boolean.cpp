#include <manifold/manifold.h>
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <limits>
#include <memory>
#include <unordered_map>
#include <vector>

#ifdef _WIN32
#define PROBE_EXPORT extern "C" __declspec(dllexport)
#else
#define PROBE_EXPORT extern "C" __attribute__((visibility("default")))
#endif

namespace {
using manifold::Manifold;
using manifold::MeshGL64;
// Status: 0 solid, 1 valid empty, 2 invalid operand, 3 calculation error, 4 exception.
struct Info {
    int32_t status = 4, rawA = -1, rawB = -1, inputA = -1, inputB = -1, result = -1;
    int32_t mergesA = 0, mergesB = 0, vertices = 0, triangles = 0;
    double volume = 0, sizeX = 0, sizeY = 0, sizeZ = 0;
};
struct Result {
    Info info;
    std::vector<double> positions;
    std::vector<int32_t> indices;
    std::vector<int32_t> surfaceIds;
    // Pairs of input operand number and original patch label, indexed by
    // output patch label / 2. Includes sources whose faces were clipped away.
    std::vector<int32_t> surfaceOrigins;
};

bool ReadMesh(MeshGL64& mesh, const double* points, int32_t vertices,
              const int32_t* indices, int32_t triangles) {
    if (!points || !indices || vertices < 3 || triangles < 1 ||
        vertices > 1000000 || triangles > 2000000) return false;
    mesh.numProp = 3;
    const size_t pointCount = 3 * static_cast<size_t>(vertices);
    const size_t indexCount = 3 * static_cast<size_t>(triangles);
    if (!std::all_of(points, points + pointCount, [](double v) { return std::isfinite(v); })) return false;
    mesh.vertProperties.assign(points, points + pointCount);
    for (size_t i = 0; i < indexCount; ++i) {
        if (indices[i] < 0 || indices[i] >= vertices) return false;
        mesh.triVerts.push_back(static_cast<uint64_t>(indices[i]));
    }
    return true;
}

// Each operand receives a separate compact patch-id domain. Manifold's
// faceID describes a planar polygon, so a curved source patch cannot be passed
// as one face. Distinct faceted triangles get distinct native face IDs, mapped
// back to their common curved source patch when the result is copied.
bool ReadSurfaceIds(MeshGL64& mesh, const int32_t* ids, int32_t count,
                    int32_t operand, std::vector<int32_t>& surfaceOrigins, std::vector<int32_t>& faceSurfaces) {
    if (count == 0) return true;
    if (!ids || count < 0 || static_cast<uint64_t>(count) != mesh.NumTri()) return false;
    std::unordered_map<int32_t, int32_t> remap;
    std::unordered_map<int32_t, uint64_t> planarFaces;
    mesh.faceID.reserve(count);
    for (int32_t i = 0; i < count; ++i) {
        const auto id = ids[i];
        if (id < 0) return false;
        auto found = remap.find(id);
        if (found == remap.end()) {
            int32_t label = static_cast<int32_t>(surfaceOrigins.size() + (id & 1));
            surfaceOrigins.push_back(operand);
            surfaceOrigins.push_back(id);
            found = remap.emplace(id, label).first;
        }
        uint64_t face = faceSurfaces.size();
        if ((id & 1) == 0) {
            // The input patch really is planar (even after affine transforms).
            auto planar = planarFaces.emplace(id, face);
            face = planar.first->second;
        }
        if (face == faceSurfaces.size())
            faceSurfaces.push_back(found->second);
        mesh.faceID.push_back(face);
    }
    return true;
}

Manifold Convert(MeshGL64 mesh, bool repair, int32_t& raw, int32_t& status, int32_t& merges) {
    Manifold solid(mesh);
    raw = static_cast<int32_t>(solid.Status());
    // Recover render-vertex seams separately for each input. Never merge across operands.
    if (repair && solid.Status() == Manifold::Error::NotManifold) {
        mesh.Merge();
        merges = static_cast<int32_t>(mesh.mergeFromVert.size());
        solid = Manifold(mesh);
    }
    status = static_cast<int32_t>(solid.Status());
    return solid;
}
}

static Result* Run(const double* a, int32_t va, const int32_t* ia, int32_t ta,
                   const int32_t* faceA, int32_t countA,
                   const double* b, int32_t vb, const int32_t* ib, int32_t tb,
                   const int32_t* faceB, int32_t countB,
                   int32_t operation, int32_t repair) noexcept {
    try {
        auto out = std::make_unique<Result>();
        MeshGL64 ma, mb;
        std::vector<int32_t> faceSurfaces;
        if (!ReadMesh(ma, a, va, ia, ta) || !ReadMesh(mb, b, vb, ib, tb) ||
            (countA == 0) != (countB == 0) ||
            !ReadSurfaceIds(ma, faceA, countA, 0, out->surfaceOrigins, faceSurfaces) ||
            !ReadSurfaceIds(mb, faceB, countB, 1, out->surfaceOrigins, faceSurfaces)) {
            out->info.status = 2;
            return out.release();
        }
        auto sa = Convert(std::move(ma), repair != 0, out->info.rawA, out->info.inputA, out->info.mergesA);
        auto sb = Convert(std::move(mb), repair != 0, out->info.rawB, out->info.inputB, out->info.mergesB);
        if (sa.Status() != Manifold::Error::NoError || sb.Status() != Manifold::Error::NoError || sa.IsEmpty() || sb.IsEmpty()) {
            out->info.status = 2;
            return out.release();
        }
        if (operation < 0 || operation > 2) { out->info.status = 3; return out.release(); }
        Manifold solid = operation == 0 ? sa - sb : operation == 1 ? sa + sb : sa ^ sb;
        out->info.result = static_cast<int32_t>(solid.Status());
        if (solid.Status() != Manifold::Error::NoError) { out->info.status = 3; return out.release(); }
        if (solid.IsEmpty()) { out->info.status = 1; return out.release(); }
        auto mesh = solid.GetMeshGL64();
        if (mesh.NumVert() > static_cast<uint64_t>(std::numeric_limits<int32_t>::max() / 3) ||
            mesh.NumTri() > static_cast<uint64_t>(std::numeric_limits<int32_t>::max() / 3)) {
            out->info.status = 3; return out.release();
        }
        auto size = solid.BoundingBox().Size();
        out->info.volume = solid.Volume();
        out->info.sizeX = size.x; out->info.sizeY = size.y; out->info.sizeZ = size.z;
        out->info.vertices = static_cast<int32_t>(mesh.NumVert());
        out->info.triangles = static_cast<int32_t>(mesh.NumTri());
        for (size_t i = 0; i < mesh.vertProperties.size(); i += mesh.numProp)
            out->positions.insert(out->positions.end(), mesh.vertProperties.begin() + i, mesh.vertProperties.begin() + i + 3);
        for (auto index : mesh.triVerts) out->indices.push_back(static_cast<int32_t>(index));
        if (mesh.faceID.size() != mesh.NumTri() || std::any_of(mesh.faceID.begin(), mesh.faceID.end(), [](uint64_t id) {
            return id > static_cast<uint64_t>(std::numeric_limits<int32_t>::max());
        })) {
            out->info.status = 3; return out.release();
        }
        for (auto id : mesh.faceID) {
            if (!faceSurfaces.empty() && id >= faceSurfaces.size()) {
                out->info.status = 3; return out.release();
            }
            out->surfaceIds.push_back(faceSurfaces.empty() ? static_cast<int32_t>(id) : faceSurfaces[id]);
        }
        out->info.status = 0;
        return out.release();
    } catch (...) {
        // No C++ exception crosses the managed boundary.
        return nullptr;
    }
}

// Keep the experimental entry point ABI unchanged. The editor uses the
// explicitly versioned variant: an older DLL cannot be called with a new signature.
PROBE_EXPORT Result* LceProbeRun(const double* a, int32_t va, const int32_t* ia, int32_t ta,
                               const double* b, int32_t vb, const int32_t* ib, int32_t tb,
                               int32_t operation, int32_t repair) noexcept {
    return Run(a, va, ia, ta, nullptr, 0, b, vb, ib, tb, nullptr, 0, operation, repair);
}

PROBE_EXPORT Result* LceProbeRunWithFaces(const double* a, int32_t va, const int32_t* ia, int32_t ta,
                                        const int32_t* faceA, int32_t countA,
                                        const double* b, int32_t vb, const int32_t* ib, int32_t tb,
                                        const int32_t* faceB, int32_t countB,
                                        int32_t operation, int32_t repair) noexcept {
    return Run(a, va, ia, ta, faceA, countA, b, vb, ib, tb, faceB, countB, operation, repair);
}

PROBE_EXPORT int32_t LceProbeInfo(const Result* result, Info* info) noexcept {
    if (!result || !info) return 0;
    *info = result->info;
    return 1;
}
PROBE_EXPORT int32_t LceProbeCopy(const Result* result, double* positions, int32_t pointCount,
                                int32_t* indices, int32_t indexCount) noexcept {
    if (!result || !positions || !indices || pointCount < 0 || indexCount < 0 ||
        static_cast<size_t>(pointCount) != result->positions.size() ||
        static_cast<size_t>(indexCount) != result->indices.size()) return 0;
    std::copy(result->positions.begin(), result->positions.end(), positions);
    std::copy(result->indices.begin(), result->indices.end(), indices);
    return 1;
}
PROBE_EXPORT int32_t LceProbeCopyFaces(const Result* result, int32_t* surfaceIds, int32_t count) noexcept {
    if (!result || !surfaceIds || count < 0 || static_cast<size_t>(count) != result->surfaceIds.size()) return 0;
    std::copy(result->surfaceIds.begin(), result->surfaceIds.end(), surfaceIds);
    return 1;
}

PROBE_EXPORT int32_t LceProbeSurfaceOriginCount(const Result* result) noexcept {
    return result ? static_cast<int32_t>(result->surfaceOrigins.size()) : -1;
}

PROBE_EXPORT int32_t LceProbeCopySurfaceOrigins(const Result* result, int32_t* origins, int32_t count) noexcept {
    if (!result || !origins || count < 0 || static_cast<size_t>(count) != result->surfaceOrigins.size()) return 0;
    std::copy(result->surfaceOrigins.begin(), result->surfaceOrigins.end(), origins);
    return 1;
}

PROBE_EXPORT void LceProbeFree(Result* result) noexcept { delete result; }
