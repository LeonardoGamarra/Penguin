using System.Runtime.InteropServices;

namespace GameLauncher.Infrastructure.Screenshots;

/// <summary>
/// Alguns launchers (ex.: o Minecraft Launcher oficial) continuam vivos
/// em segundo plano depois de abrir o jogo de verdade -- que roda num
/// processo FILHO separado (ex.: javaw.exe), com a janela de verdade. É
/// exatamente por isso que o ProcessWatcher continua contando tempo de
/// jogo (o launcher, que é o processo rastreado, segue rodando) mas o
/// screenshot falha (a janela não está nele). Usado por
/// GameScreenshotService pra procurar a janela em toda a árvore de
/// processos descendentes do processo rastreado, não só nele mesmo.
/// </summary>
internal static class ProcessTree
{
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessEntry32
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szExeFile;
    }

    private const uint Th32csSnapprocess = 0x00000002;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

    [DllImport("kernel32.dll")]
    private static extern bool Process32First(IntPtr hSnapshot, ref ProcessEntry32 lppe);

    [DllImport("kernel32.dll")]
    private static extern bool Process32Next(IntPtr hSnapshot, ref ProcessEntry32 lppe);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr hObject);

    /// <summary>
    /// O próprio processo mais todos os filhos/netos/etc. vivos no momento
    /// da chamada -- lido de um snapshot único (CreateToolhelp32Snapshot),
    /// então é uma foto do instante, não algo que acompanha sozinho.
    /// </summary>
    public static HashSet<int> GetProcessAndDescendants(int rootProcessId)
    {
        var result = new HashSet<int> { rootProcessId };

        var snapshot = CreateToolhelp32Snapshot(Th32csSnapprocess, 0);
        if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1))
            return result;

        try
        {
            var childrenByParent = new Dictionary<uint, List<uint>>();
            var entry = new ProcessEntry32 { dwSize = (uint)Marshal.SizeOf<ProcessEntry32>() };

            if (!Process32First(snapshot, ref entry))
                return result;

            do
            {
                if (!childrenByParent.TryGetValue(entry.th32ParentProcessID, out var children))
                {
                    children = new List<uint>();
                    childrenByParent[entry.th32ParentProcessID] = children;
                }
                children.Add(entry.th32ProcessID);
            } while (Process32Next(snapshot, ref entry));

            var queue = new Queue<uint>();
            queue.Enqueue((uint)rootProcessId);

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                if (!childrenByParent.TryGetValue(current, out var children))
                    continue;

                foreach (var child in children)
                {
                    if (result.Add((int)child))
                        queue.Enqueue(child);
                }
            }
        }
        finally
        {
            CloseHandle(snapshot);
        }

        return result;
    }
}
