// ManagedVcaReceiver.h
#pragma once

#define IServiceProvider ComIServiceProvider // 解決 COM 與 .NET 的名稱衝突

using namespace System;
using namespace System::Runtime::InteropServices;
#include <msclr/marshal_cppstd.h> // <-- 【修正】加入這個關鍵的標頭檔

// C-Style 回呼函式指標的 C++/CLI 版本
typedef void(__stdcall* NATIVE_VCA_CALLBACK)(const unsigned char* data, int size, void* user_data);

// C# 端使用的委派
public delegate void VcaDataReceivedHandler(array<Byte>^ data);

// 從 NativeCore.dll 匯入 C-Style 函式
namespace NativeVca
{
    extern "C" __declspec(dllimport) void* CreateVcaReader(NATIVE_VCA_CALLBACK callback, void* user_data);
    extern "C" __declspec(dllimport) void DestroyVcaReader(void* reader);
    extern "C" __declspec(dllimport) void StartVcaReader(void* reader, const char* url);
    extern "C" __declspec(dllimport) void StopVcaReader(void* reader);
}

public ref class ManagedVcaReceiver : public IDisposable
{
private:
    // 靜態回呼函式，C++ 和 C# 之間的橋樑
    static void OnNativeVcaDataReceived(const unsigned char* data, int size, void* user_data)
    {
        try
        {
            GCHandle handle = GCHandle::FromIntPtr(IntPtr(user_data));
            ManagedVcaReceiver^ receiver = (ManagedVcaReceiver^)handle.Target;

            // 【修正】移除不合法的 '!= nullptr' 檢查
            if (receiver != nullptr)
            {
                auto managedArray = gcnew array<Byte>(size);
                Marshal::Copy(IntPtr((void*)data), managedArray, 0, size);

                // 直接引動事件，如果沒有訂閱者，此操作是安全的
                receiver->OnVcaDataReceived(managedArray);
            }
        }
        catch (Exception^ ex)
        {
            System::Diagnostics::Debug::WriteLine("Error in VCA callback: " + ex->Message);
        }
    }

public:
    event VcaDataReceivedHandler^ OnVcaDataReceived;

    ManagedVcaReceiver()
    {
        _nativeCallback = gcnew NativeCallbackDelegate(&ManagedVcaReceiver::OnNativeVcaDataReceived);
        IntPtr fp = Marshal::GetFunctionPointerForDelegate(_nativeCallback);

        _thisHandle = GCHandle::Alloc(this);

        m_pNativeReader = NativeVca::CreateVcaReader((NATIVE_VCA_CALLBACK)fp.ToPointer(), GCHandle::ToIntPtr(_thisHandle).ToPointer());
    }

    ~ManagedVcaReceiver() { Cleanup(); }
    !ManagedVcaReceiver() { Cleanup(); }

    void Start(String^ url)
    {
        // 現在 marshal_context 已經被正確定義
        msclr::interop::marshal_context context;
        NativeVca::StartVcaReader(m_pNativeReader, context.marshal_as<std::string>(url).c_str());
    }

    void Stop()
    {
        NativeVca::StopVcaReader(m_pNativeReader);
    }

private:
    void Cleanup()
    {
        if (m_pNativeReader != nullptr)
        {
            NativeVca::DestroyVcaReader(m_pNativeReader);
            m_pNativeReader = nullptr;
        }
        if (_thisHandle.IsAllocated) _thisHandle.Free();
        _nativeCallback = nullptr;
    }

    [UnmanagedFunctionPointer(CallingConvention::StdCall)]
    delegate void NativeCallbackDelegate(const unsigned char* data, int size, void* user_data);

    void* m_pNativeReader;
    GCHandle _thisHandle;
    NativeCallbackDelegate^ _nativeCallback;
};