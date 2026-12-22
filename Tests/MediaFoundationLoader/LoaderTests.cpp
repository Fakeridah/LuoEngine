#include "media_foundation.h"
#include <cstdio>
#include <cwchar>
#include <cstdint>

namespace {
enum class Scenario { MissingPlatform, MissingReader, MissingExport, Available };
Scenario scenario;
int loads, releases, resolves;
bool validFlags;
HMODULE WINAPI LoadStub(LPCWSTR name, HANDLE, DWORD flags) {
    ++loads;
    validFlags = validFlags && flags == LOAD_LIBRARY_SEARCH_SYSTEM32;
    if (std::wcscmp(name, L"mfplat.dll") == 0)
        return scenario == Scenario::MissingPlatform ? nullptr : reinterpret_cast<HMODULE>(uintptr_t(1));
    if (std::wcscmp(name, L"mfreadwrite.dll") == 0)
        return scenario == Scenario::MissingReader ? nullptr : reinterpret_cast<HMODULE>(uintptr_t(2));
    validFlags = false;
    return nullptr;
}
void WINAPI UnusedExport() {}
FARPROC WINAPI ResolveStub(HMODULE module, LPCSTR name) {
    ++resolves;
    if (scenario == Scenario::MissingExport && module == reinterpret_cast<HMODULE>(uintptr_t(2)))
        return nullptr;
    if (!name || !*name) validFlags = false;
    return reinterpret_cast<FARPROC>(&UnusedExport);
}
BOOL WINAPI ReleaseStub(HMODULE) { ++releases; return TRUE; }
bool Check(Scenario s, bool available, int expectedLoads, int expectedReleases, int expectedResolves) {
    scenario = s; loads = releases = resolves = 0; validFlags = true;
    LuoMediaFoundationApi api(LoadStub, ResolveStub, ReleaseStub);
    bool ok = api.Available() == available && loads == expectedLoads &&
        releases == expectedReleases && resolves == expectedResolves && validFlags;
    ok = ok && (available ? api.Startup != nullptr : api.Startup == nullptr);
    std::printf("%s scenario=%d loads=%d releases=%d resolves=%d\n", ok ? "PASS" : "FAIL",
        int(s), loads, releases, resolves);
    return ok;
}
}
int main() {
    bool ok = true;
    ok = Check(Scenario::MissingPlatform, false, 1, 0, 0) && ok;
    ok = Check(Scenario::MissingReader, false, 2, 1, 0) && ok;
    ok = Check(Scenario::MissingExport, false, 2, 2, 6) && ok;
    ok = Check(Scenario::Available, true, 2, 0, 6) && ok;
    return ok ? 0 : 1;
}
