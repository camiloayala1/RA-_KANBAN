
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

[Serializable]
public class AuthResponse
{
    public string idToken;
    public string email;
    public string refreshToken;
    public string expiresIn;
    public string localId; // UID único del usuario en Firebase
}

[Serializable]
public class RefreshTokenResponse
{
    public string id_token;
    public string refresh_token;
    public string user_id;
    public string expires_in;
}

public class FirebaseAuthREST : MonoBehaviour
{
    public static FirebaseAuthREST Instance;

    [Header("Firebase Config")]
    [Tooltip("Browser key de Google Cloud")]
    public string apiKey = "AIzaSyCDMnoaIRLsS8R24aB7p3LYMpotWQYpqyk";

    public string CurrentUserId { get; private set; }
    public string CurrentUserEmail { get; private set; }
    public string CurrentToken { get; private set; } // <--- Token activo en memoria
    public string CurrentRefreshToken { get; private set; }

    private const string PREF_UID_KEY = "FB_USER_UID";
    private const string PREF_EMAIL_KEY = "FB_USER_EMAIL";
    private const string PREF_TOKEN_KEY = "FB_USER_TOKEN";
    private const string PREF_REFRESH_KEY = "FB_USER_REFRESH_TOKEN";

    void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
            CargarSesionGuardada();
        }
        else
        {
            Destroy(gameObject);
        }
    }

    /// <summary>
    /// Recupera la sesión anterior si el usuario no cerró sesión manualmente.
    /// </summary>
    private void CargarSesionGuardada()
    {
        if (PlayerPrefs.HasKey(PREF_UID_KEY))
        {
            CurrentUserId = PlayerPrefs.GetString(PREF_UID_KEY);
            CurrentUserEmail = PlayerPrefs.GetString(PREF_EMAIL_KEY, "");
            CurrentToken = PlayerPrefs.GetString(PREF_TOKEN_KEY, "");
            CurrentRefreshToken = PlayerPrefs.GetString(PREF_REFRESH_KEY, "");
            Debug.Log($"[FirebaseAuthREST] Sesión recuperada para: {CurrentUserEmail} ({CurrentUserId})");
        }
    }

    private void GuardarSesion(string uid, string email, string token, string refreshToken = "")
    {
        CurrentUserId = uid;
        if (!string.IsNullOrEmpty(email)) CurrentUserEmail = email;
        CurrentToken = token;
        if (!string.IsNullOrEmpty(refreshToken)) CurrentRefreshToken = refreshToken;

        PlayerPrefs.SetString(PREF_UID_KEY, CurrentUserId);
        PlayerPrefs.SetString(PREF_EMAIL_KEY, CurrentUserEmail ?? "");
        PlayerPrefs.SetString(PREF_TOKEN_KEY, CurrentToken ?? "");
        if (!string.IsNullOrEmpty(CurrentRefreshToken))
            PlayerPrefs.SetString(PREF_REFRESH_KEY, CurrentRefreshToken);
        PlayerPrefs.Save();
    }

    /// <summary>
    /// Renueva silenciosamente el idToken de Firebase (expira tras 1 hora) usando el refreshToken guardado.
    /// </summary>
    public IEnumerator RefrescarToken(Action<bool> callback)
    {
        if (string.IsNullOrEmpty(CurrentRefreshToken))
        {
            callback?.Invoke(false);
            yield break;
        }

        string url = $"https://securetoken.googleapis.com/v1/token?key={apiKey}";
        WWWForm form = new WWWForm();
        form.AddField("grant_type", "refresh_token");
        form.AddField("refresh_token", CurrentRefreshToken);

        using (UnityWebRequest req = UnityWebRequest.Post(url, form))
        {
            yield return req.SendWebRequest();

            if (req.result == UnityWebRequest.Result.Success)
            {
                RefreshTokenResponse res = JsonUtility.FromJson<RefreshTokenResponse>(req.downloadHandler.text);
                if (res != null && !string.IsNullOrEmpty(res.id_token))
                {
                    string uid = !string.IsNullOrEmpty(res.user_id) ? res.user_id : CurrentUserId;
                    GuardarSesion(uid, CurrentUserEmail, res.id_token, res.refresh_token);
                    Debug.Log("[FirebaseAuthREST] Token de sesión renovado automáticamente.");
                    callback?.Invoke(true);
                    yield break;
                }
            }

            Debug.LogWarning("[FirebaseAuthREST] No se pudo renovar el token de sesión.");
            callback?.Invoke(false);
        }
    }

    /// <summary>
    /// Inicia sesión con correo y contraseña.
    /// </summary>
    public void IniciarSesion(string email, string password, Action<bool, string> callback)
    {
        StartCoroutine(RutinaLogin(email, password, (exito, respuesta) =>
        {
            if (exito)
            {
                callback?.Invoke(true, CurrentUserEmail);
            }
            else
            {
                callback?.Invoke(false, respuesta);
            }
        }));
    }

    /// <summary>
    /// Crea una cuenta nueva en Firebase Auth con correo y contraseña.
    /// </summary>
    public void Registrarse(string email, string password, Action<bool, string> callback)
    {
        StartCoroutine(RutinaRegistro(email, password, (exito, respuesta) =>
        {
            if (exito)
            {
                callback?.Invoke(true, CurrentUserEmail);
            }
            else
            {
                callback?.Invoke(false, respuesta);
            }
        }));
    }

    /// <summary>
    /// Intenta iniciar sesión; si la cuenta no existe en Firebase, la crea automáticamente (Mantenido por retrocompatibilidad).
    /// </summary>
    public void IniciarOSuscribir(string email, string password, Action<bool, string> callback)
    {
        StartCoroutine(RutinaLogin(email, password, (exitoLogin, respLogin) =>
        {
            if (exitoLogin)
            {
                callback?.Invoke(true, CurrentUserEmail);
            }
            else
            {
                // Si falla el login (por ejemplo cuenta nueva), intenta el registro
                StartCoroutine(RutinaRegistro(email, password, (exitoRegistro, respRegistro) =>
                {
                    if (exitoRegistro)
                    {
                        callback?.Invoke(true, CurrentUserEmail);
                    }
                    else
                    {
                        callback?.Invoke(false, respRegistro);
                    }
                }));
            }
        }));
    }

    private IEnumerator RutinaLogin(string email, string password, Action<bool, string> callback)
    {
        string url = $"https://identitytoolkit.googleapis.com/v1/accounts:signInWithPassword?key={apiKey}";
        string payload = "{\"email\":\"" + email + "\",\"password\":\"" + password + "\",\"returnSecureToken\":true}";

        using (UnityWebRequest req = new UnityWebRequest(url, "POST"))
        {
            byte[] bodyRaw = System.Text.Encoding.UTF8.GetBytes(payload);
            req.uploadHandler = new UploadHandlerRaw(bodyRaw);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");

            yield return req.SendWebRequest();

            if (req.result == UnityWebRequest.Result.Success)
            {
                AuthResponse res = JsonUtility.FromJson<AuthResponse>(req.downloadHandler.text);
                GuardarSesion(res.localId, res.email, res.idToken, res.refreshToken);
                callback?.Invoke(true, CurrentUserId);
            }
            else
            {
                callback?.Invoke(false, req.downloadHandler.text);
            }
        }
    }

    private IEnumerator RutinaRegistro(string email, string password, Action<bool, string> callback)
    {
        string url = $"https://identitytoolkit.googleapis.com/v1/accounts:signUp?key={apiKey}";
        string payload = "{\"email\":\"" + email + "\",\"password\":\"" + password + "\",\"returnSecureToken\":true}";

        using (UnityWebRequest req = new UnityWebRequest(url, "POST"))
        {
            byte[] bodyRaw = System.Text.Encoding.UTF8.GetBytes(payload);
            req.uploadHandler = new UploadHandlerRaw(bodyRaw);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");

            yield return req.SendWebRequest();

            if (req.result == UnityWebRequest.Result.Success)
            {
                AuthResponse res = JsonUtility.FromJson<AuthResponse>(req.downloadHandler.text);
                GuardarSesion(res.localId, res.email, res.idToken, res.refreshToken);
                callback?.Invoke(true, CurrentUserId);
            }
            else
            {
                callback?.Invoke(false, req.downloadHandler.text);
            }
        }
    }

    public void CerrarSesion()
    {
        CurrentUserId = "";
        CurrentUserEmail = "";
        CurrentToken = "";
        CurrentRefreshToken = "";

        PlayerPrefs.DeleteKey(PREF_UID_KEY);
        PlayerPrefs.DeleteKey(PREF_EMAIL_KEY);
        PlayerPrefs.DeleteKey(PREF_TOKEN_KEY);
        PlayerPrefs.DeleteKey(PREF_REFRESH_KEY);
        PlayerPrefs.Save();

        Debug.Log("[FirebaseAuthREST] Sesión cerrada y eliminada de PlayerPrefs.");
    }
}