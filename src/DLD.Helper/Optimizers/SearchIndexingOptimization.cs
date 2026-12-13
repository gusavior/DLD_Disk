using System.Runtime.InteropServices;
using DLD.Core.Models;

namespace DLD.Helper.Optimizers;

public sealed class SearchIndexingOptimization : IOptimizationAction
{
    public OptimizationId Id => OptimizationId.SearchIndexing;

    public static string ValidateTargetVolume(string? targetVolume, string? systemDrive = null)
    {
        if (string.IsNullOrWhiteSpace(targetVolume))
        {
            throw new InvalidOperationException("Selecione um volume SSD secundário (ex.: D:) para esta otimização.");
        }

        string normalized = targetVolume.Trim().TrimEnd('\\').ToUpperInvariant();
        if (normalized.Length == 1 && char.IsLetter(normalized[0]))
        {
            normalized += ":";
        }

        if (normalized.Length != 2 || !char.IsLetter(normalized[0]) || normalized[1] != ':')
        {
            throw new InvalidOperationException($"Volume inválido: '{targetVolume}'. Use o formato 'D:'.");
        }

        string sysDrive = (systemDrive ?? Environment.GetEnvironmentVariable("SystemDrive") ?? "C:")
            .Trim().TrimEnd('\\').ToUpperInvariant();

        if (normalized.Equals(sysDrive, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"O volume do sistema ({sysDrive}) é protegido e não pode ter a indexação desativada para não degradar o Menu Iniciar e Configurações do Windows.");
        }

        return normalized;
    }

    public OptimizationItemStatus CheckStatus(OptimizerBackupFile backup, string? targetVolume = null)
    {
        if (string.IsNullOrWhiteSpace(targetVolume))
        {
            return new OptimizationItemStatus(
                Id,
                "Desativar Indexação em SSD secundário",
                "Adiciona regra de exclusão instantânea no Windows Search para volumes SSD secundários (sem reescrever arquivos), reduzindo gravações contínuas em segundo plano.",
                "Buscas instantâneas pelo Windows Search no volume escolhido ficam desativadas (o disco C: do sistema permanece protegido).",
                IsApplicable: false,
                IsApplied: false,
                CanRevert: false,
                CurrentStateText: "Nenhum volume SSD secundário detectado.");
        }

        string vol = ValidateTargetVolume(targetVolume);
        bool? included = TryIsVolumeIncludedInSearchScope(vol);
        bool isExcluded = included == false;
        bool canRevert = backup.Entries.ContainsKey(OptimizerCoordinator.BuildKey(Id, vol));

        return new OptimizationItemStatus(
            Id,
            $"Desativar Indexação no SSD ({vol})",
            $"Exclui o volume {vol} do Windows Search via ISearchCrawlScopeManager (instantâneo e sem amplificação de escrita).",
            $"Pesquisas instantâneas pelo Windows Search dentro de {vol} ficam desativadas.",
            IsApplicable: included.HasValue,
            IsApplied: isExcluded,
            CanRevert: canRevert,
            CurrentStateText: included switch
            {
                true => $"Indexação ativa em {vol}",
                false => $"Volume {vol} excluído da indexação",
                _ => "Serviço Windows Search indisponível"
            },
            TargetVolume: vol);
    }

    public string CaptureCurrentState(string? targetVolume = null)
    {
        string vol = ValidateTargetVolume(targetVolume);
        bool? included = TryIsVolumeIncludedInSearchScope(vol);
        return included == false ? "excluded" : "included";
    }

    public void Apply(string? targetVolume = null)
    {
        string vol = ValidateTargetVolume(targetVolume);
        string url = BuildVolumeScopeUrl(vol);

        var csm = GetCrawlScopeManager();
        try
        {
            csm.AddUserScopeRule(url, fInclude: 0, fOverrideChildren: 1, fFollowFlags: 0);
            csm.SaveAll();
        }
        finally
        {
            Marshal.FinalReleaseComObject(csm);
        }
    }

    public void Revert(string originalState, string? targetVolume = null)
    {
        string vol = ValidateTargetVolume(targetVolume);
        string url = BuildVolumeScopeUrl(vol);

        var csm = GetCrawlScopeManager();
        try
        {
            csm.RemoveScopeRule(url);
            if (string.Equals(originalState, "included", StringComparison.OrdinalIgnoreCase))
            {
                csm.AddUserScopeRule(url, fInclude: 1, fOverrideChildren: 0, fFollowFlags: 0);
            }
            csm.SaveAll();
        }
        finally
        {
            Marshal.FinalReleaseComObject(csm);
        }
    }

    public static bool? TryIsVolumeIncludedInSearchScope(string volume)
    {
        try
        {
            string url = BuildVolumeScopeUrl(volume);
            var csm = GetCrawlScopeManager();
            try
            {
                csm.IncludedInCrawlScope(url, out int included);
                if (included != 0)
                {
                    return true;
                }

                csm.HasChildScopeRule(url, out int hasChild);
                return hasChild != 0;
            }
            finally
            {
                Marshal.FinalReleaseComObject(csm);
            }
        }
        catch
        {
            return null;
        }
    }

    private static string BuildVolumeScopeUrl(string volume) =>
        $"file:///{volume.TrimEnd('\\')}\\";

    private static ISearchCrawlScopeManager GetCrawlScopeManager()
    {
        var clsid = new Guid("7D096C5F-AC08-4F1F-BEB7-5C22C517CE39");
        var type = Type.GetTypeFromCLSID(clsid, throwOnError: true)!;
        var manager = (ISearchManager)Activator.CreateInstance(type)!;
        try
        {
            manager.GetCatalog("SystemIndex", out var catalog);
            try
            {
                catalog.GetCrawlScopeManager(out var csm);
                return csm;
            }
            finally
            {
                if (catalog is not null) Marshal.FinalReleaseComObject(catalog);
            }
        }
        finally
        {
            Marshal.FinalReleaseComObject(manager);
        }
    }

    // Exact Windows SDK SearchAPI.idl vtable layouts (InterfaceIsIUnknown)
    [ComImport, Guid("AB310581-AC80-11D1-8DF3-00C04FB6EF69"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISearchManager
    {
        void GetIndexerVersionStr([MarshalAs(UnmanagedType.LPWStr)] out string ppszVersionString);
        void GetIndexerVersion(out uint pdwMajor, out uint pdwMinor);
        void GetParameter([MarshalAs(UnmanagedType.LPWStr)] string pszName, out IntPtr ppValue);
        void SetParameter([MarshalAs(UnmanagedType.LPWStr)] string pszName, IntPtr pValue);
        void get_ProxyName([MarshalAs(UnmanagedType.LPWStr)] out string ppszProxyName);
        void get_BypassList([MarshalAs(UnmanagedType.LPWStr)] out string ppszBypassList);
        void SetProxy(int sUseProxy, int fLocalByPassProxy, uint dwPortNumber, [MarshalAs(UnmanagedType.LPWStr)] string pszProxyName, [MarshalAs(UnmanagedType.LPWStr)] string pszByPassList);
        void GetCatalog([MarshalAs(UnmanagedType.LPWStr)] string pszCatalog, out ISearchCatalogManager ppCatalogManager);
    }

    [ComImport, Guid("AB310581-AC80-11D1-8DF3-00C04FB6EF50"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISearchCatalogManager
    {
        void get_Name([MarshalAs(UnmanagedType.LPWStr)] out string pszName);
        void GetParameter([MarshalAs(UnmanagedType.LPWStr)] string pszName, out IntPtr ppValue);
        void SetParameter([MarshalAs(UnmanagedType.LPWStr)] string pszName, IntPtr pValue);
        void GetCatalogStatus(out int pStatus, out int pPausedReason);
        void Reset();
        void Reindex();
        void ReindexMatchingURLs([MarshalAs(UnmanagedType.LPWStr)] string pszPattern);
        void ReindexSearchRoot([MarshalAs(UnmanagedType.LPWStr)] string pszRootURL);
        void put_ConnectTimeout(uint dwConnectTimeout);
        void get_ConnectTimeout(out uint pdwConnectTimeout);
        void put_DataTimeout(uint dwDataTimeout);
        void get_DataTimeout(out uint pdwDataTimeout);
        void NumberOfItems(out int plCount);
        void NumberOfItemsToIndex(out int plIncrementalCount, out int plNotificationQueue, out int plHighPriorityQueue);
        void URLBeingIndexed([MarshalAs(UnmanagedType.LPWStr)] out string pszUrl);
        void GetURLIndexingState([MarshalAs(UnmanagedType.LPWStr)] string pszURL, out uint pdwState);
        void GetPersistentItemsChangedSink(out IntPtr ppISearchPersistentItemsChangedSink);
        void RegisterViewForNotification([MarshalAs(UnmanagedType.LPWStr)] string pszView, IntPtr pViewChangedSink, out uint pdwRegistrationCookie);
        void GetItemsChangedSink(IntPtr pISearchNotifyInlineSite, ref Guid riid, out IntPtr ppv, out Guid pguidCatalogResetSignature, out Guid pguidCheckPointSignature, out uint pdwLastCheckPointNumber);
        void UnregisterViewForNotification(uint dwRegistrationCookie);
        void SetExtensionClusion([MarshalAs(UnmanagedType.LPWStr)] string pszExtension, int fExclude);
        void EnumerateExcludedExtensions(out IntPtr ppEnum);
        void GetQueryHelper(out IntPtr ppSearchQueryHelper);
        void put_DiacriticSensitivity(int fDiacriticSensitive);
        void get_DiacriticSensitivity(out int pfDiacriticSensitive);
        void GetCrawlScopeManager(out ISearchCrawlScopeManager ppCrawlScopeManager);
    }

    [ComImport, Guid("AB310581-AC80-11D1-8DF3-00C04FB6EF55"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISearchCrawlScopeManager
    {
        void AddDefaultScopeRule([MarshalAs(UnmanagedType.LPWStr)] string pszURL, int fInclude, uint fFollowFlags);
        void AddRoot(IntPtr pSearchRoot);
        void RemoveRoot([MarshalAs(UnmanagedType.LPWStr)] string pszURL);
        void EnumerateRoots(out IntPtr ppSearchRoots);
        void AddHierarchicalScope([MarshalAs(UnmanagedType.LPWStr)] string pszURL, int fInclude, int fDefault, int fOverrideChildren);
        void AddUserScopeRule([MarshalAs(UnmanagedType.LPWStr)] string pszURL, int fInclude, int fOverrideChildren, uint fFollowFlags);
        void RemoveScopeRule([MarshalAs(UnmanagedType.LPWStr)] string pszURL);
        void EnumerateScopeRules(out IntPtr ppSearchScopeRules);
        void HasParentScopeRule([MarshalAs(UnmanagedType.LPWStr)] string pszURL, out int pfHasParentRule);
        void HasChildScopeRule([MarshalAs(UnmanagedType.LPWStr)] string pszURL, out int pfHasChildRule);
        void IncludedInCrawlScope([MarshalAs(UnmanagedType.LPWStr)] string pszURL, out int pfIsIncluded);
        void IncludedInCrawlScopeEx([MarshalAs(UnmanagedType.LPWStr)] string pszURL, out int pfIsIncluded, out int pReason);
        void RevertToDefaultScopes();
        void SaveAll();
        void GetParentScopeVersionId([MarshalAs(UnmanagedType.LPWStr)] string pszURL, out int plScopeId);
        void RemoveDefaultScopeRule([MarshalAs(UnmanagedType.LPWStr)] string pszURL);
    }
}
