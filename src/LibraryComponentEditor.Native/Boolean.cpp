#include <manifold/manifold.h>
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <limits>
#include <memory>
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

PROBE_EXPORT Result* LceProbeRun(const double* a, int32_t va, const int32_t* ia, int32_t ta,
                               const double* b, int32_t vb, const int32_t* ib, int32_t tb,
                               int32_t operation, int32_t repair) noexcept {
    try {
        auto out = std::make_unique<Result>();
        MeshGL64 ma, mb;
        if (!ReadMesh(ma, a, va, ia, ta) || !ReadMesh(mb, b, vb, ib, tb)) {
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
        out->info.status = 0;
        return out.release();
    } catch (...) {
        // No C++ exception crosses the managed boundary.
        return nullptr;
    }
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
PROBE_EXPORT void LceProbeFree(Result* result) noexcept { delete result; }
