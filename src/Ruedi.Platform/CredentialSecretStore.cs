using System.Runtime.InteropServices;
using Ruedi.Core.Settings;
using Windows.Security.Credentials;

namespace Ruedi.Platform;

/// <summary>
/// Secrets in Windows' credential store (Control Panel → Credential Manager → Web credentials), under the resource
/// "Ruedi": protected by the user's Windows sign-in, and never in the settings file.
/// </summary>
public sealed class CredentialSecretStore : ISecretStore
{
    private const string Resource = "Ruedi";

    /// <summary>HRESULT_FROM_WIN32(ERROR_NOT_FOUND): what <see cref="PasswordVault.Retrieve"/> throws for a missing secret.</summary>
    private const int ElementNotFound = unchecked((int)0x80070490);

    private readonly PasswordVault _vault = new();

    public string? Read(string name)
    {
        try
        {
            var credential = _vault.Retrieve(Resource, name);
            credential.RetrievePassword();
            return credential.Password;
        }
        catch (COMException ex) when (ex.HResult == ElementNotFound)
        {
            return null;
        }
        catch (COMException ex)
        {
            // The vault itself failed (locked, service unavailable): the secret can't be used now. Settings and
            // providers read this as "no secret" and show their setup hint; there is nothing better to offer.
            System.Diagnostics.Debug.WriteLine($"Credential store unavailable: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Stores <paramref name="value"/> (or removes the secret for an empty one). Called while the user types into a
    /// settings field, so a failing vault never throws: the secret just isn't stored, as <see cref="Read"/> then shows.
    /// </summary>
    public void Write(string name, string? value)
    {
        try
        {
            TryRemove(name);
            if (!string.IsNullOrEmpty(value))
            {
                _vault.Add(new PasswordCredential(Resource, name, value));
            }
        }
        catch (COMException ex)
        {
            System.Diagnostics.Debug.WriteLine($"Credential store unavailable: {ex.Message}");
        }
    }

    /// <summary>
    /// Removes every secret Ruedi stored (all credentials under the resource "Ruedi"). False when the vault failed and
    /// some may be left; true when none are left, including when there were none.
    /// </summary>
    public bool TryRemoveAll()
    {
        try
        {
            foreach (var credential in _vault.FindAllByResource(Resource))
            {
                _vault.Remove(credential);
            }

            return true;
        }
        catch (COMException ex) when (ex.HResult == ElementNotFound)
        {
            return true;
        }
        catch (COMException ex)
        {
            System.Diagnostics.Debug.WriteLine($"Credential store unavailable: {ex.Message}");
            return false;
        }
    }

    private void TryRemove(string name)
    {
        try
        {
            _vault.Remove(_vault.Retrieve(Resource, name));
        }
        catch (COMException ex) when (ex.HResult == ElementNotFound)
        {
            // Nothing stored yet.
        }
    }
}
