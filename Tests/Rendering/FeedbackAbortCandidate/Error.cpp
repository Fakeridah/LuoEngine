#include "luo_api.h"
#include "luo_error.h"
#include <string>

static thread_local std::string lastError;
void LuoSetError(const char* message) { lastError = message ? message : ""; }
extern "C" const char* LUO_CALL LuoLastError() { return lastError.c_str(); }
