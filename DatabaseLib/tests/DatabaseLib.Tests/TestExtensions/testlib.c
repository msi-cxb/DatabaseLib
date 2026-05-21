/*
 * testlib.c -- Minimal SQLite test extension for DatabaseLib.Tests
 *
 * Registers a single SQL function: testlib_version() -> "testlib-1.0"
 *
 * No external headers required. Resolves SQLite API at runtime via
 * GetModuleHandle/GetProcAddress, forward-declared without windows.h.
 *
 * Compile (Windows x64 MSVC):
 *   cl /LD /O2 /W0 testlib.c /Fe:testlib.dll kernel32.lib
 */

/* Forward-declare Win32 APIs — no windows.h needed on x64 */
void* GetModuleHandleA(const char*);
void* GetProcAddress(void*, const char*);

#define SQLITE_OK   0
#define SQLITE_UTF8 1

typedef struct sqlite3         sqlite3;
typedef struct sqlite3_context sqlite3_context;
typedef struct sqlite3_value   sqlite3_value;

typedef void (*sqlite3_result_text_fn)(sqlite3_context*, const char*, int, void*);
typedef int  (*sqlite3_create_function_fn)(
    sqlite3*, const char*, int, int, void*,
    void (*xFunc)(sqlite3_context*, int, sqlite3_value**),
    void*, void*);

static sqlite3_result_text_fn     g_result_text;
static sqlite3_create_function_fn g_create_function;

static void testlib_version(sqlite3_context* ctx, int argc, sqlite3_value** argv) {
    g_result_text(ctx, "testlib-1.0", -1, (void*)0);
}

__declspec(dllexport)
int sqlite3_testlib_init(sqlite3* db, char** pzErrMsg, const void* pApi) {
    void* h = GetModuleHandleA("e_sqlite3.dll");
    if (!h) return 1;

    g_result_text     = (sqlite3_result_text_fn)    GetProcAddress(h, "sqlite3_result_text");
    g_create_function = (sqlite3_create_function_fn)GetProcAddress(h, "sqlite3_create_function");
    if (!g_result_text || !g_create_function) return 1;

    return g_create_function(db, "testlib_version", 0, SQLITE_UTF8, (void*)0,
        testlib_version, (void*)0, (void*)0);
}
