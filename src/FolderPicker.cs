using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

static class FolderPicker {
 [ComImport,Guid("42f85136-db7e-439c-85f1-e4075d135fc8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IFileDialog {
  [PreserveSig] int Show(IntPtr owner);
  void SetFileTypes(uint count,IntPtr specs);
  void SetFileTypeIndex(uint index);
  void GetFileTypeIndex(out uint index);
  void Advise(IntPtr handler,out uint cookie);
  void Unadvise(uint cookie);
  void SetOptions(uint options);
  void GetOptions(out uint options);
  void SetDefaultFolder(IShellItem folder);
  void SetFolder(IShellItem folder);
  void GetFolder(out IShellItem folder);
  void GetCurrentSelection(out IShellItem item);
  void SetFileName([MarshalAs(UnmanagedType.LPWStr)]string name);
  void GetFileName(out IntPtr name);
  void SetTitle([MarshalAs(UnmanagedType.LPWStr)]string title);
  void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)]string label);
  void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)]string label);
  void GetResult(out IShellItem item);
 }
 [ComImport,Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IShellItem {
  void BindToHandler(IntPtr context,ref Guid handler,ref Guid iid,out IntPtr obj);
  void GetParent(out IShellItem item);
  void GetDisplayName(uint kind,[MarshalAs(UnmanagedType.LPWStr)]out string name);
 }
 [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
 static extern int SHCreateItemFromParsingName(string path,IntPtr bind,ref Guid iid,out IShellItem item);
 public static string Choose(Window window,string path,string title){
 var d=(IFileDialog)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")));
 try{
 uint flags;d.GetOptions(out flags);d.SetOptions(flags|0x20|0x40);
 d.SetTitle(title);
 IShellItem folder;Guid iid=typeof(IShellItem).GUID;
 if(path!=null&&SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out folder)==0)d.SetFolder(folder);
 int hr=d.Show(new WindowInteropHelper(window).Handle);
 if(hr==unchecked((int)0x800704C7))return null;
 Marshal.ThrowExceptionForHR(hr);
 IShellItem item;d.GetResult(out item);
 string name;item.GetDisplayName(0x80058000,out name);return name;
 }finally{Marshal.ReleaseComObject(d);}
 }
}
