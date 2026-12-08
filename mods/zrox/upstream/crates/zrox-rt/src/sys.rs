//! The OS and CRT, called through the game's own import slots.
//!
//! Nothing here links against a system library: each call loads the function pointer from the
//! game's IAT slot recorded in the link block. The symbols a freestanding image must define
//! (`memcpy` and friends, the allocator, `__chkstk`) are emitted into the mod by
//! `register!`, which forwards to the functions here.

use alloc::vec::Vec;
use core::alloc::{GlobalAlloc, Layout};
use core::cell::UnsafeCell;
use core::ffi::c_void;
use core::ops::{Deref, DerefMut};

use zrox_layout::Imp;

use crate::link::import;

macro_rules! imp {
    ($i:ident : fn($($a:ty),*) $(-> $r:ty)?) => {{
        let f = import(Imp::$i);
        // SAFETY: the patcher resolved this slot to the named import of the game.
        #[allow(unused_unsafe)]
        let f = unsafe { core::mem::transmute::<usize, unsafe extern "system" fn($($a),*) $(-> $r)?>(f) };
        f
    }};
}

/// A file function of the HOST's own kernel32, not the game's import of it (Launcher do Rafa, 03/12/2026).
///
/// Inside a compatibility layer the game's imports are the layer's own versions: its `GetModuleFileNameW(NULL)`
/// answers the GAME's path (not the running program's) and its file functions may refuse writes under the game's
/// folder (Whiplash NVIDIA makes the whole package read-only to the title: the mod ran without `zrox.log`, saved
/// places or a chosen language, and the launcher's panel counted it as not running in 82% of the long sessions).
/// The mod's own files (log, `zrox.toml`, `mods\<name>\store.txt`) are not the game's: they go through Windows
/// itself, beside the program that is really running (the port's .exe, where the launcher writes `zrox.toml`).
/// Resolved once from the loaded kernelbase/kernel32 ([`crate::win32`]); where that is not possible (a host test,
/// another platform) the game's import is used, as before.
macro_rules! host_or {
    ($name:literal, $fallback:expr, fn($($a:ty),*) $(-> $r:ty)?) => {{
        use core::sync::atomic::{AtomicUsize, Ordering};
        static CACHE: AtomicUsize = AtomicUsize::new(0);
        let mut f = CACHE.load(Ordering::Relaxed);
        if f == 0 {
            f = host_proc($name).unwrap_or(1);
            CACHE.store(f, Ordering::Relaxed);
        }
        if f > 1 {
            // SAFETY: the host's export of this name; the signature is the documented one.
            #[allow(unused_unsafe)]
            Some(unsafe { core::mem::transmute::<usize, unsafe extern "system" fn($($a),*) $(-> $r)?>(f) })
        } else {
            $fallback
        }
    }};
}

/// `name` in the host's kernelbase.dll, else kernel32.dll (the address, never 0 or 1).
fn host_proc(name: &str) -> Option<usize> {
    // SAFETY: a walk of this process's own loaded modules; `None` off Windows x64.
    let p = unsafe {
        crate::win32::resolve_proc("kernelbase.dll", name).or_else(|| crate::win32::resolve_proc("kernel32.dll", name))
    }?;
    Some(p as usize).filter(|&a| a > 1)
}

// --- CRT -------------------------------------------------------------------------------------------

/// Ends the process through the CRT's `abort`.
pub fn abort() -> ! {
    unsafe { imp!(ABORT: fn())() };
    loop {
        core::hint::spin_loop();
    }
}

/// # Safety
/// As C `memcpy`.
pub unsafe fn memcpy(d: *mut c_void, s: *const c_void, n: usize) -> *mut c_void {
    imp!(MEMCPY: fn(*mut c_void, *const c_void, usize) -> *mut c_void)(d, s, n)
}
/// # Safety
/// As C `memmove`.
pub unsafe fn memmove(d: *mut c_void, s: *const c_void, n: usize) -> *mut c_void {
    imp!(MEMMOVE: fn(*mut c_void, *const c_void, usize) -> *mut c_void)(d, s, n)
}
/// # Safety
/// As C `memset`.
pub unsafe fn memset(d: *mut c_void, c: i32, n: usize) -> *mut c_void {
    imp!(MEMSET: fn(*mut c_void, i32, usize) -> *mut c_void)(d, c, n)
}
/// # Safety
/// As C `memcmp`.
pub unsafe fn memcmp(a: *const c_void, b: *const c_void, n: usize) -> i32 {
    imp!(MEMCMP: fn(*const c_void, *const c_void, usize) -> i32)(a, b, n)
}
/// # Safety
/// As MSVC's `__CxxFrameHandler3`.
pub unsafe fn cxx_frame_handler3(rec: *mut c_void, frame: *mut c_void, ctx: *mut c_void, dctx: *mut c_void) -> i32 {
    imp!(CXX_FRAME_HANDLER3: fn(*mut c_void, *mut c_void, *mut c_void, *mut c_void) -> i32)(rec, frame, ctx, dctx)
}

/// The game's CRT heap as a Rust allocator. `malloc` is 16-byte aligned on x64; larger alignments
/// over-allocate and keep the original pointer just below the returned block.
pub struct GameHeap;

unsafe impl GlobalAlloc for GameHeap {
    unsafe fn alloc(&self, l: Layout) -> *mut u8 {
        if l.align() <= 16 {
            return imp!(MALLOC: fn(usize) -> *mut u8)(l.size().max(1));
        }
        let raw = imp!(MALLOC: fn(usize) -> *mut u8)(l.size() + l.align() + 8);
        if raw.is_null() {
            return raw;
        }
        let p = ((raw as usize + 8 + l.align() - 1) & !(l.align() - 1)) as *mut u8;
        (p as *mut *mut u8).sub(1).write(raw);
        p
    }
    unsafe fn dealloc(&self, p: *mut u8, l: Layout) {
        let raw = if l.align() <= 16 { p } else { (p as *mut *mut u8).sub(1).read() };
        imp!(FREE: fn(*mut u8))(raw)
    }
    unsafe fn realloc(&self, p: *mut u8, l: Layout, new: usize) -> *mut u8 {
        if l.align() <= 16 {
            return imp!(REALLOC: fn(*mut u8, usize) -> *mut u8)(p, new.max(1));
        }
        let n = self.alloc(Layout::from_size_align_unchecked(new, l.align()));
        if !n.is_null() {
            memcpy(n as *mut c_void, p as *const c_void, l.size().min(new));
            self.dealloc(p, l);
        }
        n
    }
}

// --- Threads, locks, time ----------------------------------------------------------------------------

/// Starts an OS thread running `f(arg)`. Returns whether it started.
///
/// Mods run their actions inside the hook; a thread is only for work that must not block it
/// (writing a large file, for example). It must not touch game state.
///
/// # Safety
/// `f` must be sound to run on another thread with `arg`, which must stay valid for as long as `f`
/// uses it.
pub unsafe fn spawn_thread(f: unsafe extern "system" fn(*mut c_void) -> u32, arg: *mut c_void) -> bool {
    let h = unsafe {
        imp!(CREATE_THREAD: fn(*mut c_void, usize, unsafe extern "system" fn(*mut c_void) -> u32, *mut c_void, u32, *mut u32) -> *mut c_void)(
            core::ptr::null_mut(),
            0,
            f,
            arg,
            0,
            core::ptr::null_mut(),
        )
    };
    if !h.is_null() {
        unsafe { imp!(CLOSE_HANDLE: fn(*mut c_void) -> i32)(h) };
    }
    !h.is_null()
}

pub fn sleep_ms(ms: u32) {
    unsafe { imp!(SLEEP: fn(u32))(ms) }
}

pub fn thread_id() -> u32 {
    unsafe { imp!(GET_CURRENT_THREAD_ID: fn() -> u32)() }
}

/// Milliseconds on a monotonic clock (arbitrary origin).
pub fn now_ms() -> u64 {
    now_us() / 1000
}

/// Microseconds on the same monotonic clock as [`now_ms`].
pub fn now_us() -> u64 {
    let (mut c, mut f) = (0i64, 0i64);
    unsafe {
        imp!(QPC: fn(*mut i64) -> i32)(&mut c);
        imp!(QPF: fn(*mut i64) -> i32)(&mut f);
    }
    if f <= 0 {
        return 0;
    }
    ((c as i128 * 1_000_000) / f as i128) as u64
}

/// A mutex on the game's slim reader/writer lock imports (`SRWLOCK_INIT` is all zeroes, so it can
/// be a `static`).
pub struct Mutex<T> {
    lock: UnsafeCell<usize>,
    value: UnsafeCell<T>,
}

unsafe impl<T: Send> Sync for Mutex<T> {}
unsafe impl<T: Send> Send for Mutex<T> {}

impl<T> Mutex<T> {
    pub const fn new(v: T) -> Self {
        Self {
            lock: UnsafeCell::new(0),
            value: UnsafeCell::new(v),
        }
    }
    pub fn lock(&self) -> MutexGuard<'_, T> {
        unsafe { imp!(ACQUIRE_SRW_EXCLUSIVE: fn(*mut usize))(self.lock.get()) };
        MutexGuard { m: self }
    }
}

/// Takes a slim reader/writer lock (exclusive) that lives anywhere, e.g. in memory mods share.
///
/// # Safety
/// `lock` must point at an SRWLOCK (a zero-initialised pointer-sized word) that stays valid.
pub unsafe fn srw_acquire(lock: *mut usize) {
    #[cfg(not(test))]
    imp!(ACQUIRE_SRW_EXCLUSIVE: fn(*mut usize))(lock);
    #[cfg(test)]
    let _ = lock;
}

/// Releases a lock taken with [`srw_acquire`].
///
/// # Safety
/// The calling thread must hold `lock`.
pub unsafe fn srw_release(lock: *mut usize) {
    #[cfg(not(test))]
    imp!(RELEASE_SRW_EXCLUSIVE: fn(*mut usize))(lock);
    #[cfg(test)]
    let _ = lock;
}

pub struct MutexGuard<'a, T> {
    m: &'a Mutex<T>,
}

impl<T> Deref for MutexGuard<'_, T> {
    type Target = T;
    fn deref(&self) -> &T {
        unsafe { &*self.m.value.get() }
    }
}
impl<T> DerefMut for MutexGuard<'_, T> {
    fn deref_mut(&mut self) -> &mut T {
        unsafe { &mut *self.m.value.get() }
    }
}
impl<T> Drop for MutexGuard<'_, T> {
    fn drop(&mut self) {
        unsafe { imp!(RELEASE_SRW_EXCLUSIVE: fn(*mut usize))(self.m.lock.get()) };
    }
}

// --- Debug output and files ----------------------------------------------------------------------------

/// Sends a NUL-terminated string to the debugger channel.
pub fn debug_string(s: &[u8]) {
    debug_assert_eq!(s.last(), Some(&0));
    unsafe { imp!(OUTPUT_DEBUG_STRING_A: fn(*const u8))(s.as_ptr()) }
}

type Handle = *mut c_void;
const INVALID_HANDLE: isize = -1;
const GENERIC_READ: u32 = 0x8000_0000;
const GENERIC_WRITE: u32 = 0x4000_0000;
/// Others may read, write, rename and delete the files Z-ROX opens: a log can be followed,
/// rotated or removed while the game runs, and a mod loaded again by a tool can reopen its log.
const FILE_SHARE_ALL: u32 = 1 | 2 | 4;
const CREATE_ALWAYS: u32 = 2;
const OPEN_EXISTING: u32 = 3;
const FILE_ATTRIBUTE_NORMAL: u32 = 0x80;

/// A NUL-terminated UTF-16 path.
#[derive(Clone)]
pub struct WidePath(Vec<u16>);

impl WidePath {
    /// The path plus `suffix` (e.g. `".tmp"`).
    pub fn with_suffix(&self, suffix: &str) -> Self {
        let mut v = self.0.clone();
        v.pop();
        v.extend(suffix.encode_utf16());
        v.push(0);
        Self(v)
    }

    /// The path without its terminating NUL.
    pub fn units(&self) -> &[u16] {
        &self.0[..self.0.len() - 1]
    }

    /// Joins UTF-16 parts and a UTF-8 tail.
    pub fn join(parts: &[&[u16]], tail: &str) -> Self {
        let mut v: Vec<u16> = parts.iter().flat_map(|p| p.iter().copied()).collect();
        v.extend(tail.encode_utf16());
        v.push(0);
        Self(v)
    }
}

/// An open file.
pub struct File(Handle);

unsafe impl Send for File {}

impl File {
    fn open(path: &WidePath, access: u32, disposition: u32) -> Option<Self> {
        let h = unsafe {
            host_or!("CreateFileW", Some(imp!(CREATE_FILE_W: fn(*const u16, u32, u32, *mut c_void, u32, u32, Handle) -> Handle)), fn(*const u16, u32, u32, *mut c_void, u32, u32, Handle) -> Handle).unwrap()(
                path.0.as_ptr(),
                access,
                FILE_SHARE_ALL,
                core::ptr::null_mut(),
                disposition,
                FILE_ATTRIBUTE_NORMAL,
                core::ptr::null_mut(),
            )
        };
        (h as isize != INVALID_HANDLE && !h.is_null()).then_some(Self(h))
    }

    /// Creates (or truncates) a file for writing.
    pub fn create(path: &WidePath) -> Option<Self> {
        Self::open(path, GENERIC_WRITE, CREATE_ALWAYS)
    }

    /// Writes all of `data`. Returns whether it worked.
    pub fn write(&mut self, data: &[u8]) -> bool {
        let mut written = 0u32;
        let ok = unsafe {
            host_or!("WriteFile", Some(imp!(WRITE_FILE: fn(Handle, *const u8, u32, *mut u32, *mut c_void) -> i32)), fn(Handle, *const u8, u32, *mut u32, *mut c_void) -> i32).unwrap()(
                self.0,
                data.as_ptr(),
                data.len() as u32,
                &mut written,
                core::ptr::null_mut(),
            )
        };
        ok != 0 && written as usize == data.len()
    }

    pub fn flush(&mut self) {
        unsafe { host_or!("FlushFileBuffers", Some(imp!(FLUSH_FILE_BUFFERS: fn(Handle) -> i32)), fn(Handle) -> i32).unwrap()(self.0) };
    }
}

impl Drop for File {
    fn drop(&mut self) {
        unsafe { host_or!("CloseHandle", Some(imp!(CLOSE_HANDLE: fn(Handle) -> i32)), fn(Handle) -> i32).unwrap()(self.0) };
    }
}

/// Reads a whole small file (at most `max` bytes). `None` if it can't be opened.
pub fn read_file(path: &WidePath, max: usize) -> Option<Vec<u8>> {
    let f = File::open(path, GENERIC_READ, OPEN_EXISTING)?;
    let mut out = Vec::new();
    let mut buf = [0u8; 1024];
    loop {
        let mut n = 0u32;
        let ok = unsafe {
            host_or!("ReadFile", Some(imp!(READ_FILE: fn(Handle, *mut u8, u32, *mut u32, *mut c_void) -> i32)), fn(Handle, *mut u8, u32, *mut u32, *mut c_void) -> i32).unwrap()(
                f.0,
                buf.as_mut_ptr(),
                buf.len() as u32,
                &mut n,
                core::ptr::null_mut(),
            )
        };
        if ok == 0 || n == 0 || out.len() >= max {
            break;
        }
        out.extend_from_slice(&buf[..n as usize]);
    }
    out.truncate(max);
    Some(out)
}

/// The folder of the program that is really running (the port's .exe; a patched game's own folder), UTF-16 with a
/// trailing separator (empty if unknown). Asked of Windows itself ([`host_or`]): the layer's version answers the
/// game's folder, where the launcher does not write `zrox.toml` and the mod may not be allowed to write.
pub fn exe_dir() -> Vec<u16> {
    let mut buf = [0u16; 520];
    let n = unsafe {
        host_or!("GetModuleFileNameW", Some(imp!(GET_MODULE_FILE_NAME_W: fn(*mut c_void, *mut u16, u32) -> u32)), fn(*mut c_void, *mut u16, u32) -> u32).unwrap()(core::ptr::null_mut(), buf.as_mut_ptr(), buf.len() as u32)
    } as usize;
    if n == 0 || n >= buf.len() {
        return Vec::new();
    }
    let cut = buf[..n]
        .iter()
        .rposition(|&c| c == b'\\' as u16 || c == b'/' as u16)
        .map_or(0, |i| i + 1);
    buf[..cut].to_vec()
}

// --- Optional imports ------------------------------------------------------------------------------

/// A game import that is not in the link block, looked up by name once (see
/// [`crate::link::optional_import`]) and cached. `None` when the game doesn't import it.
macro_rules! opt_imp {
    ($name:literal : fn($($a:ty),*) $(-> $r:ty)?) => {{
        use core::sync::atomic::{AtomicUsize, Ordering};
        static CACHE: AtomicUsize = AtomicUsize::new(0);
        let mut f = CACHE.load(Ordering::Relaxed);
        if f == 0 && crate::link::is_linked() {
            f = crate::link::optional_import($name).unwrap_or(1);
            CACHE.store(f, Ordering::Relaxed);
        }
        if f <= 1 {
            None
        } else {
            // SAFETY: the game's import slot for this name; the signature is the documented one.
            Some(unsafe { core::mem::transmute::<usize, unsafe extern "system" fn($($a),*) $(-> $r)?>(f) })
        }
    }};
}

const INVALID_ATTRIBUTES: u32 = u32::MAX;
const ATTRIBUTE_DIRECTORY: u32 = 0x10;

/// The file's attributes, `None` if it doesn't exist (or the game imports no `GetFileAttributesW`).
pub fn file_attributes(path: &WidePath) -> Option<u32> {
    let f = host_or!("GetFileAttributesW", opt_imp!("GetFileAttributesW": fn(*const u16) -> u32), fn(*const u16) -> u32)?;
    let a = unsafe { f(path.0.as_ptr()) };
    (a != INVALID_ATTRIBUTES).then_some(a)
}

/// Whether `path` exists and is a folder.
pub fn is_dir(path: &WidePath) -> bool {
    file_attributes(path).is_some_and(|a| a & ATTRIBUTE_DIRECTORY != 0)
}

/// Creates a folder (its parent must exist). True if it exists afterwards.
pub fn create_dir(path: &WidePath) -> bool {
    if is_dir(path) {
        return true;
    }
    let Some(f) = host_or!("CreateDirectoryW", opt_imp!("CreateDirectoryW": fn(*const u16, *mut c_void) -> i32), fn(*const u16, *mut c_void) -> i32) else { return false };
    unsafe { f(path.0.as_ptr(), core::ptr::null_mut()) };
    is_dir(path)
}

/// Deletes a file. True if it is gone afterwards.
pub fn delete_file(path: &WidePath) -> bool {
    if let Some(f) = host_or!("DeleteFileW", opt_imp!("DeleteFileW": fn(*const u16) -> i32), fn(*const u16) -> i32) {
        unsafe { f(path.0.as_ptr()) };
    }
    file_attributes(path).is_none()
}

/// Renames `from` to `to`, replacing `to` if it exists. Returns whether it worked.
pub fn rename_replace(from: &WidePath, to: &WidePath) -> bool {
    const REPLACE_EXISTING: u32 = 1;
    const WRITE_THROUGH: u32 = 8;
    let Some(f) = host_or!("MoveFileExW", opt_imp!("MoveFileExW": fn(*const u16, *const u16, u32) -> i32), fn(*const u16, *const u16, u32) -> i32) else { return false };
    unsafe { f(from.0.as_ptr(), to.0.as_ptr(), REPLACE_EXISTING | WRITE_THROUGH) != 0 }
}

/// Writes a whole file so that a reader (or a crash) sees either the old or the new contents: the
/// data goes to `<path>.tmp`, which then replaces `path`. Without `MoveFileExW` in the game, the
/// file is written in place. Returns whether it worked.
pub fn write_file_atomic(path: &WidePath, data: &[u8]) -> bool {
    let tmp = path.with_suffix(".tmp");
    let written = File::create(&tmp).is_some_and(|mut f| {
        let ok = f.write(data);
        f.flush();
        ok
    });
    if written && rename_replace(&tmp, path) {
        return true;
    }
    delete_file(&tmp);
    File::create(path).is_some_and(|mut f| {
        let ok = f.write(data);
        f.flush();
        ok
    })
}

/// One entry of a folder listing.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct DirEntry {
    pub name: alloc::string::String,
    pub is_dir: bool,
    pub size: u64,
    /// Last-write time (a Windows `FILETIME`: 100 ns units).
    pub modified: u64,
}

/// The entries of the folder `dir` (`.` and `..` left out). `None` if it can't be listed.
pub fn list_dir(dir: &WidePath) -> Option<Vec<DirEntry>> {
    let first = host_or!("FindFirstFileW", opt_imp!("FindFirstFileW": fn(*const u16, *mut u8) -> Handle), fn(*const u16, *mut u8) -> Handle)?;
    let next = host_or!("FindNextFileW", opt_imp!("FindNextFileW": fn(Handle, *mut u8) -> i32), fn(Handle, *mut u8) -> i32)?;
    let close = host_or!("FindClose", opt_imp!("FindClose": fn(Handle) -> i32), fn(Handle) -> i32)?;
    let mut pattern: Vec<u16> = dir.units().to_vec();
    if !matches!(pattern.last(), Some(&c) if c == b'\\' as u16 || c == b'/' as u16) {
        pattern.push(b'\\' as u16);
    }
    pattern.extend("*".encode_utf16());
    pattern.push(0);
    // WIN32_FIND_DATAW: attributes (0), last write low (20) and high (24), size high (28) and low
    // (32), name (44, 260 units); 592 bytes.
    let mut data = [0u8; 640];
    let h = unsafe { first(pattern.as_ptr(), data.as_mut_ptr()) };
    if h as isize == INVALID_HANDLE || h.is_null() {
        return None;
    }
    let mut out = Vec::new();
    loop {
        let rd = |o: usize| u32::from_le_bytes([data[o], data[o + 1], data[o + 2], data[o + 3]]);
        let units: Vec<u16> = (0..260)
            .map(|i| u16::from_le_bytes([data[44 + 2 * i], data[45 + 2 * i]]))
            .take_while(|&c| c != 0)
            .collect();
        let name = alloc::string::String::from_utf16_lossy(&units);
        if name != "." && name != ".." {
            out.push(DirEntry {
                name,
                is_dir: rd(0) & ATTRIBUTE_DIRECTORY != 0,
                size: ((rd(28) as u64) << 32) | rd(32) as u64,
                modified: ((rd(24) as u64) << 32) | rd(20) as u64,
            });
        }
        if unsafe { next(h, data.as_mut_ptr()) } == 0 || out.len() >= 4096 {
            break;
        }
    }
    unsafe { close(h) };
    Some(out)
}

/// `(size, last-write time)` of the file at `path` (no wildcards), `None` if it doesn't exist.
pub fn file_stamp(path: &WidePath) -> Option<(u64, u64)> {
    let first = host_or!("FindFirstFileW", opt_imp!("FindFirstFileW": fn(*const u16, *mut u8) -> Handle), fn(*const u16, *mut u8) -> Handle)?;
    let close = host_or!("FindClose", opt_imp!("FindClose": fn(Handle) -> i32), fn(Handle) -> i32)?;
    let mut data = [0u8; 640];
    let h = unsafe { first(path.0.as_ptr(), data.as_mut_ptr()) };
    if h as isize == INVALID_HANDLE || h.is_null() {
        return None;
    }
    unsafe { close(h) };
    let rd = |o: usize| u32::from_le_bytes([data[o], data[o + 1], data[o + 2], data[o + 3]]) as u64;
    Some(((rd(28) << 32) | rd(32), (rd(24) << 32) | rd(20)))
}

// --- Loading DLLs ----------------------------------------------------------------------------------

/// Loads the DLL at `path` with the game's own `LoadLibraryExW` (or, failing that and if `ansi` is
/// given, `LoadLibraryExA` with that ANSI path), and returns its base address. The system loader
/// maps it, applies its relocations and registers its unwind data; a Z-ROX mod image has no imports
/// and no entry point, so nothing of it runs. `None` if it couldn't be loaded, or the game imports
/// neither function. Used by hot reload (`zrox::hot`); there is no way to unload a DLL again.
pub fn load_library(path: &WidePath, ansi: Option<&[u8]>) -> Option<usize> {
    if let Some(f) = opt_imp!("LoadLibraryExW": fn(*const u16, usize, u32) -> usize) {
        let m = unsafe { f(path.0.as_ptr(), 0, 0) };
        if m != 0 {
            return Some(m);
        }
    }
    let a = ansi?;
    let f = opt_imp!("LoadLibraryExA": fn(*const u8, usize, u32) -> usize)?;
    let mut z = a.to_vec();
    z.push(0);
    let m = unsafe { f(z.as_ptr(), 0, 0) };
    (m != 0).then_some(m)
}

// --- Process-wide memory ---------------------------------------------------------------------------

const MEM_COMMIT: u32 = 0x1000;
const MEM_RESERVE: u32 = 0x2000;
const PAGE_READWRITE: u32 = 0x04;

/// Commits `size` bytes of zeroed read-write memory at exactly `addr`. `false` if that range is
/// taken (by anything) or the game imports no `VirtualAlloc`.
pub fn alloc_at(addr: usize, size: usize) -> bool {
    let Some(f) = opt_imp!("VirtualAlloc": fn(usize, usize, u32, u32) -> usize) else { return false };
    unsafe { f(addr, size, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE) == addr }
}

/// What the OS says about the page at `addr`.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Region {
    pub base: usize,
    pub size: usize,
    pub committed: bool,
    /// Page protection (`PAGE_*`).
    pub protect: u32,
}

impl Region {
    pub fn readable(&self) -> bool {
        self.committed && self.protect & 0x100 == 0 && self.protect & 0xEE != 0
    }
    pub fn writable(&self) -> bool {
        self.committed && self.protect & 0x100 == 0 && self.protect & 0xCC != 0
    }
    pub fn executable(&self) -> bool {
        self.committed && self.protect & 0x100 == 0 && self.protect & 0xF0 != 0
    }
}

/// The region `addr` lies in (`VirtualQueryEx` on this process), asked now: never from the memo of answered
/// runs. Every check made before a WRITE uses this one. Each question is counted and timed ([`query_stats`]),
/// and its answer is remembered for the reads that follow ([`readable_run`]).
pub fn query(addr: usize) -> Option<Region> {
    let t0 = now_us();
    let r = ask(addr);
    let took = now_us().saturating_sub(t0);
    note_question(took, r.map_or(0, |r| r.size));
    if let Some(r) = &r {
        if let Some(mut m) = MEMO.try_lock() {
            m.remember(r, memo_step(), t0 / 1000);
        }
    }
    r
}

// --- The memo of answered runs (e17k) ----------------------------------------------------------------
//
// One region question costs as long as the run of equal pages after the address is (measured in the game:
// 47 ms at the start of a 3977 MB run, 1-6 ms in the 1 GB runs, 2-3 us in small blocks), and the game's data
// lives in exactly those runs. A guarded read used to ask one question each, so a few thousand of them stopped
// the game for minutes (the lists walk the first time the player sat in a vehicle, v1.17.10). Reads now ask the
// memo first: an answer is trusted within the same mod step only, and for at most [`MEMO_MS`] even then.

/// Runs remembered (least recently used out).
pub const MEMO_SIZE: usize = 16;
/// How long a remembered answer is trusted at most, also within one step.
pub const MEMO_MS: u64 = 50;
/// A region question this slow is told in the log ([`take_slow_note`]).
pub const SLOW_US: u64 = 5_000;

/// What a check needs.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Need {
    /// A read: may be answered from the memo.
    Read,
    /// A check before a write: never answered from the memo.
    Write,
}

/// One answered run: [base, end) with its rights, when and in which step it was asked.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct MemoEntry {
    pub base: usize,
    pub end: usize,
    pub readable: bool,
    pub writable: bool,
    pub step: u64,
    pub at_ms: u64,
    used: u64,
}

/// The memo itself (pure: the step and the clock are handed in, so it is unit-tested).
#[derive(Debug)]
pub struct RegionMemo {
    e: [Option<MemoEntry>; MEMO_SIZE],
    tick: u64,
}

impl Default for RegionMemo {
    fn default() -> Self {
        Self::new()
    }
}

impl RegionMemo {
    pub const fn new() -> Self {
        Self { e: [None; MEMO_SIZE], tick: 0 }
    }

    fn fresh(e: &MemoEntry, step: u64, now_ms: u64) -> bool {
        e.step == step && now_ms >= e.at_ms && now_ms - e.at_ms <= MEMO_MS
    }

    /// The remembered run holding `a`, when it may be trusted now (`Need::Write`: never).
    pub fn run(&mut self, a: usize, need: Need, step: u64, now_ms: u64) -> Option<MemoEntry> {
        if need == Need::Write {
            return None;
        }
        self.tick += 1;
        let tick = self.tick;
        let e = self.e.iter_mut().flatten().find(|e| a >= e.base && a < e.end && Self::fresh(e, step, now_ms))?;
        e.used = tick;
        Some(*e)
    }

    /// Whether `n` bytes at `a` may be read, from the memo: `None` when it does not know (ask the OS). The
    /// meaning is the OS answer's: the run holding `a` is committed and readable (no guard, no no-access) and
    /// `a + n` lies inside it.
    pub fn answer(&mut self, a: usize, n: usize, need: Need, step: u64, now_ms: u64) -> Option<bool> {
        let e = self.run(a, need, step, now_ms)?;
        Some(e.readable && a.checked_add(n).is_some_and(|end| end <= e.end))
    }

    /// Remembers what the OS said about the run starting at `r.base` (any older entry it overlaps goes).
    pub fn remember(&mut self, r: &Region, step: u64, now_ms: u64) {
        let (base, end) = (r.base, r.base.saturating_add(r.size));
        if end <= base {
            return;
        }
        self.tick += 1;
        for slot in self.e.iter_mut() {
            if slot.is_some_and(|e| e.base < end && base < e.end) {
                *slot = None;
            }
        }
        let entry = MemoEntry { base, end, readable: r.readable(), writable: r.writable(), step, at_ms: now_ms, used: self.tick };
        // An empty or stale place first, else the least recently used one.
        let i = self
            .e
            .iter()
            .position(|s| s.is_none_or(|e| !Self::fresh(&e, step, now_ms)))
            .unwrap_or_else(|| (0..MEMO_SIZE).min_by_key(|&i| self.e[i].map_or(0, |e| e.used)).unwrap_or(0));
        self.e[i] = Some(entry);
    }

    /// How many entries are held (stale ones included).
    pub fn len(&self) -> usize {
        self.e.iter().flatten().count()
    }

    pub fn is_empty(&self) -> bool {
        self.len() == 0
    }
}

/// A lock that is only tried: a thread that finds it held asks the OS instead of waiting.
struct TryLock<T> {
    busy: core::sync::atomic::AtomicBool,
    v: UnsafeCell<T>,
}
// SAFETY: the value is only reached through `try_lock`, which admits one thread at a time.
unsafe impl<T> Sync for TryLock<T> {}

struct TryGuard<'a, T>(&'a TryLock<T>);

impl<T> TryLock<T> {
    fn try_lock(&self) -> Option<TryGuard<'_, T>> {
        use core::sync::atomic::Ordering;
        (!self.busy.swap(true, Ordering::Acquire)).then_some(TryGuard(self))
    }
}
impl<T> Deref for TryGuard<'_, T> {
    type Target = T;
    fn deref(&self) -> &T {
        // SAFETY: held.
        unsafe { &*self.0.v.get() }
    }
}
impl<T> DerefMut for TryGuard<'_, T> {
    fn deref_mut(&mut self) -> &mut T {
        // SAFETY: held.
        unsafe { &mut *self.0.v.get() }
    }
}
impl<T> Drop for TryGuard<'_, T> {
    fn drop(&mut self) {
        self.0.busy.store(false, core::sync::atomic::Ordering::Release);
    }
}

static MEMO: TryLock<RegionMemo> = TryLock { busy: core::sync::atomic::AtomicBool::new(false), v: UnsafeCell::new(RegionMemo::new()) };
static STEP: core::sync::atomic::AtomicU64 = core::sync::atomic::AtomicU64::new(0);

/// A new mod step begins: no answer of the memo is trusted across it. Called by the runtime at every step.
pub fn memo_new_step() {
    STEP.fetch_add(1, core::sync::atomic::Ordering::Relaxed);
}

fn memo_step() -> u64 {
    STEP.load(core::sync::atomic::Ordering::Relaxed)
}

/// Whether `n` bytes at `a` may be READ (never use it before a write: [`query`] is asked fresh for that):
/// from the memo when it knows, else one region question.
pub fn readable_for(a: usize, n: usize) -> bool {
    if a == 0 {
        return false;
    }
    if let Some(mut m) = MEMO.try_lock() {
        if let Some(yes) = m.answer(a, n, Need::Read, memo_step(), now_ms()) {
            drop(m);
            count_memo();
            return yes;
        }
    }
    query(a).is_some_and(|r| r.readable() && a.checked_add(n).is_some_and(|e| e <= r.base + r.size))
}

/// The readable run holding `a` for reads: (start, end), from the memo when it knows, else one region question.
pub fn readable_run(a: usize) -> Option<(usize, usize)> {
    if let Some(mut m) = MEMO.try_lock() {
        if let Some(e) = m.run(a, Need::Read, memo_step(), now_ms()) {
            drop(m);
            count_memo();
            return e.readable.then_some((e.base, e.end));
        }
    }
    query(a).filter(|r| r.readable()).map(|r| (r.base, r.base + r.size))
}

// --- Counting and timing the region questions ---

static ASKED: core::sync::atomic::AtomicU64 = core::sync::atomic::AtomicU64::new(0);
static FROM_MEMO: core::sync::atomic::AtomicU64 = core::sync::atomic::AtomicU64::new(0);
static SLOWEST_US: core::sync::atomic::AtomicU64 = core::sync::atomic::AtomicU64::new(0);
static SLOWEST_SIZE: core::sync::atomic::AtomicU64 = core::sync::atomic::AtomicU64::new(0);
/// Slow questions not yet told: count, the slowest of them (us) and its run's size.
static SLOW_COUNT: core::sync::atomic::AtomicU64 = core::sync::atomic::AtomicU64::new(0);
static SLOW_WORST_US: core::sync::atomic::AtomicU64 = core::sync::atomic::AtomicU64::new(0);
static SLOW_WORST_SIZE: core::sync::atomic::AtomicU64 = core::sync::atomic::AtomicU64::new(0);
static SLOW_TOLD_MS: core::sync::atomic::AtomicU64 = core::sync::atomic::AtomicU64::new(0);

fn count_memo() {
    FROM_MEMO.fetch_add(1, core::sync::atomic::Ordering::Relaxed);
}

fn note_question(took_us: u64, size: usize) {
    use core::sync::atomic::Ordering::Relaxed;
    ASKED.fetch_add(1, Relaxed);
    if SLOWEST_US.fetch_max(took_us, Relaxed) < took_us {
        SLOWEST_SIZE.store(size as u64, Relaxed);
    }
    if took_us >= SLOW_US {
        SLOW_COUNT.fetch_add(1, Relaxed);
        if SLOW_WORST_US.fetch_max(took_us, Relaxed) < took_us {
            SLOW_WORST_SIZE.store(size as u64, Relaxed);
        }
    }
}

/// The region questions so far.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct QueryStats {
    /// Asked of the OS (reads and write checks).
    pub asked: u64,
    /// Reads answered from the memo instead.
    pub from_memo: u64,
    /// The slowest question (us) and the size of its run (bytes).
    pub slowest_us: u64,
    pub slowest_size: u64,
}

pub fn query_stats() -> QueryStats {
    use core::sync::atomic::Ordering::Relaxed;
    QueryStats { asked: ASKED.load(Relaxed), from_memo: FROM_MEMO.load(Relaxed), slowest_us: SLOWEST_US.load(Relaxed), slowest_size: SLOWEST_SIZE.load(Relaxed) }
}

/// The slow questions (5 ms or more) since the last note, at most once a second: (how many, the slowest in us,
/// the size of its run in bytes). `None` when there were none or a note was given less than a second ago.
pub fn take_slow_note(now_ms: u64) -> Option<(u64, u64, u64)> {
    use core::sync::atomic::Ordering::Relaxed;
    if SLOW_COUNT.load(Relaxed) == 0 {
        return None;
    }
    let last = SLOW_TOLD_MS.load(Relaxed);
    if last != 0 && now_ms.saturating_sub(last) < 1000 {
        return None;
    }
    SLOW_TOLD_MS.store(now_ms.max(1), Relaxed);
    let n = SLOW_COUNT.swap(0, Relaxed);
    let us = SLOW_WORST_US.swap(0, Relaxed);
    let size = SLOW_WORST_SIZE.swap(0, Relaxed);
    Some((n, us, size))
}

/// One region question of the OS (`VirtualQueryEx` on this process).
fn ask(addr: usize) -> Option<Region> {
    let q = opt_imp!("VirtualQueryEx": fn(Handle, usize, *mut u8, usize) -> usize)?;
    let me = opt_imp!("GetCurrentProcess": fn() -> Handle)?;
    // MEMORY_BASIC_INFORMATION: base (0), region size (24), state (32), protect (36); 48 bytes.
    let mut m = [0u8; 48];
    if unsafe { q(me(), addr, m.as_mut_ptr(), m.len()) } < 40 {
        return None;
    }
    let u64_at = |o: usize| u64::from_le_bytes(m[o..o + 8].try_into().unwrap_or([0; 8]));
    let u32_at = |o: usize| u32::from_le_bytes(m[o..o + 4].try_into().unwrap_or([0; 4]));
    Some(Region {
        base: u64_at(0) as usize,
        size: u64_at(24) as usize,
        committed: u32_at(32) == MEM_COMMIT,
        protect: u32_at(36),
    })
}

#[cfg(test)]
mod memo_tests {
    use super::*;

    fn region(base: usize, size: usize, protect: u32) -> Region {
        Region { base, size, committed: true, protect }
    }
    const RW: u32 = 0x04;
    const RO: u32 = 0x02;
    const NOACCESS: u32 = 0x01;
    const GUARD_RW: u32 = 0x104;

    #[test]
    fn a_read_inside_a_remembered_run_is_answered_and_one_past_its_end_is_no() {
        let mut m = RegionMemo::new();
        assert_eq!(m.answer(0x1000, 8, Need::Read, 1, 100), None, "empty: ask the OS");
        m.remember(&region(0x1000, 0x3000, RW), 1, 100);
        assert_eq!(m.answer(0x1000, 8, Need::Read, 1, 100), Some(true), "hit");
        assert_eq!(m.answer(0x3FF8, 8, Need::Read, 1, 120), Some(true), "the last 8 bytes");
        assert_eq!(m.answer(0x3FF9, 8, Need::Read, 1, 120), Some(false), "a + n past the end: as the OS answer says");
        assert_eq!(m.answer(usize::MAX - 2, 8, Need::Read, 1, 120), None, "outside every run: a miss");
        assert_eq!(m.answer(0x4000, 1, Need::Read, 1, 120), None, "the next run is not known: a miss");
        assert_eq!(m.answer(0x0FFF, 1, Need::Read, 1, 120), None, "before the run: a miss");
        assert_eq!(m.answer(0x2000, 0, Need::Read, 1, 120), Some(true));
    }

    #[test]
    fn an_answer_expires_with_the_step_and_after_50_ms() {
        let mut m = RegionMemo::new();
        m.remember(&region(0x1000, 0x1000, RO), 7, 1_000);
        assert_eq!(m.answer(0x1800, 4, Need::Read, 7, 1_000 + MEMO_MS), Some(true), "50 ms: still");
        assert_eq!(m.answer(0x1800, 4, Need::Read, 7, 1_000 + MEMO_MS + 1), None, "51 ms: asked again");
        assert_eq!(m.answer(0x1800, 4, Need::Read, 8, 1_001), None, "the next step: asked again");
        assert_eq!(m.answer(0x1800, 4, Need::Read, 7, 999), None, "a clock that went back: asked again");
    }

    #[test]
    fn a_not_readable_answer_is_remembered_no_longer_than_a_readable_one() {
        let mut m = RegionMemo::new();
        m.remember(&region(0x1000, 0x1000, NOACCESS), 1, 0);
        m.remember(&region(0x8000, 0x1000, GUARD_RW), 1, 0);
        m.remember(&Region { base: 0x10000, size: 0x1000, committed: false, protect: 0 }, 1, 0);
        assert_eq!(m.answer(0x1000, 1, Need::Read, 1, 10), Some(false), "no access");
        assert_eq!(m.answer(0x8000, 1, Need::Read, 1, 10), Some(false), "a guard page");
        assert_eq!(m.answer(0x10000, 1, Need::Read, 1, 10), Some(false), "not committed");
        assert_eq!(m.answer(0x1000, 1, Need::Read, 1, MEMO_MS + 1), None);
        assert_eq!(m.answer(0x8000, 1, Need::Read, 2, 10), None);
    }

    #[test]
    fn a_write_check_is_never_answered_from_the_memo() {
        let mut m = RegionMemo::new();
        m.remember(&region(0x1000, 0x1000, RW), 1, 0);
        assert_eq!(m.answer(0x1000, 4, Need::Write, 1, 0), None);
        assert_eq!(m.run(0x1000, Need::Write, 1, 0), None);
        assert_eq!(m.answer(0x1000, 4, Need::Read, 1, 0), Some(true));
    }

    #[test]
    fn the_least_recently_used_run_goes_and_an_overlapping_answer_replaces_the_old_one() {
        let mut m = RegionMemo::new();
        for i in 0..MEMO_SIZE {
            m.remember(&region(0x10_0000 * (i + 1), 0x1000, RW), 1, 0);
        }
        assert_eq!(m.len(), MEMO_SIZE);
        // The first run is used now: the second is then the least recently used one.
        assert_eq!(m.answer(0x10_0000, 1, Need::Read, 1, 0), Some(true));
        m.remember(&region(0x7000_0000, 0x1000, RW), 1, 0);
        assert_eq!(m.len(), MEMO_SIZE);
        assert_eq!(m.answer(0x10_0000, 1, Need::Read, 1, 0), Some(true), "used lately: kept");
        assert_eq!(m.answer(0x20_0000, 1, Need::Read, 1, 0), None, "least recently used: gone");
        assert_eq!(m.answer(0x7000_0000, 1, Need::Read, 1, 0), Some(true));
        // A newer answer about the same pages (here: no longer readable) replaces the older one.
        m.remember(&region(0x30_0000, 0x1000, NOACCESS), 1, 1);
        assert_eq!(m.answer(0x30_0000, 1, Need::Read, 1, 1), Some(false));
        // A stale entry is taken before a fresh one is pushed out.
        let mut s = RegionMemo::new();
        s.remember(&region(0x1000, 0x1000, RW), 1, 0);
        for i in 0..MEMO_SIZE - 1 {
            s.remember(&region(0x10_0000 * (i + 1), 0x1000, RW), 2, 0);
        }
        s.remember(&region(0x9000_0000, 0x1000, RW), 2, 0);
        assert!((0..MEMO_SIZE - 1).all(|i| s.answer(0x10_0000 * (i + 1), 1, Need::Read, 2, 0) == Some(true)));
    }

    #[test]
    fn a_thousand_reads_in_one_big_run_ask_once() {
        // The cost the brief measured: def_item asks five, a walk a few thousand; in one step they ask one.
        let mut m = RegionMemo::new();
        let mut asked = 0;
        for i in 0..1000usize {
            let a = 0x2_0000_0000 + i * 0x40;
            if m.answer(a, 8, Need::Read, 3, 5).is_none() {
                asked += 1;
                m.remember(&region(0x2_0000_0000, 3977 << 20, RW), 3, 5);
            }
        }
        assert_eq!(asked, 1);
    }

    #[test]
    fn slow_questions_are_noted_at_most_once_a_second() {
        note_question(6_000, 1 << 30);
        note_question(12_000, 3977 << 20);
        note_question(100, 4096);
        let (n, us, size) = take_slow_note(10_000).unwrap();
        assert_eq!((n, us, size), (2, 12_000, 3977 << 20));
        note_question(7_000, 1 << 20);
        assert_eq!(take_slow_note(10_500), None, "within a second of the last note");
        assert_eq!(take_slow_note(11_000), Some((1, 7_000, 1 << 20)));
        assert_eq!(take_slow_note(13_000), None, "none since");
        let s = query_stats();
        assert!(s.asked >= 4 && s.slowest_us >= 12_000);
    }
}
