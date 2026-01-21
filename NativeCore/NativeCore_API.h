#ifdef NATIVECORE_EXPORTS
#define NATIVE_CORE_API __declspec(dllexport)
#else
#define NATIVE_CORE_API __declspec(dllimport)
#endif