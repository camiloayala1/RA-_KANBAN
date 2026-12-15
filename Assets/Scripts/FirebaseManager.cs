using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

public class FirebaseManager : MonoBehaviour
{
    public static FirebaseManager Instance;

    public static TableroData TableroActivo = null;

    [Header("Configuración Firebase")]
    [Tooltip("URL base de tu Realtime Database")]
    public string databaseURL = "https://ra-kanban-app-default-rtdb.firebaseio.com/";

    void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    /// <summary>
    /// Genera la ruta aislada en Firebase para el usuario actual (/usuarios/{UID}/).
    /// </summary>
    private string ObtenerRutaUsuario()
    {
        string uid = "invitado";
        if (FirebaseAuthREST.Instance != null && !string.IsNullOrEmpty(FirebaseAuthREST.Instance.CurrentUserId))
        {
            uid = FirebaseAuthREST.Instance.CurrentUserId;
        }
        return $"{databaseURL.TrimEnd('/')}/usuarios/{uid}/";
    }

    private string ObtenerParametroAuth()
    {
        if (FirebaseAuthREST.Instance != null && !string.IsNullOrEmpty(FirebaseAuthREST.Instance.CurrentToken))
        {
            return $"?auth={FirebaseAuthREST.Instance.CurrentToken}";
        }
        return "";
    }

    public void GuardarTablero(TableroData tablero, Action<bool> callback)
    {
        StartCoroutine(RutinaGuardar(tablero, callback));
    }

    private IEnumerator RutinaGuardar(TableroData tablero, Action<bool> callback, bool yaReintento = false)
    {
        string url = $"{ObtenerRutaUsuario()}tableros/{tablero.id}.json{ObtenerParametroAuth()}";
        string jsonData = JsonUtility.ToJson(tablero);

        using (UnityWebRequest req = UnityWebRequest.Put(url, jsonData))
        {
            req.SetRequestHeader("Content-Type", "application/json");
            yield return req.SendWebRequest();

            if (req.result == UnityWebRequest.Result.Success)
            {
                callback?.Invoke(true);
            }
            else if (!yaReintento && req.responseCode == 401 && FirebaseAuthREST.Instance != null)
            {
                bool renovado = false;
                yield return FirebaseAuthREST.Instance.RefrescarToken(ok => renovado = ok);
                if (renovado)
                {
                    yield return RutinaGuardar(tablero, callback, true);
                    yield break;
                }
                callback?.Invoke(false);
            }
            else
            {
                Debug.LogError("Error al guardar en Firebase: " + req.error);
                callback?.Invoke(false);
            }
        }
    }

    public void ObtenerTableros(Action<string> callback)
    {
        StartCoroutine(RutinaObtenerTableros(callback));
    }

    private IEnumerator RutinaObtenerTableros(Action<string> callback, bool yaReintento = false)
    {
        string url = $"{ObtenerRutaUsuario()}tableros.json{ObtenerParametroAuth()}";

        using (UnityWebRequest req = UnityWebRequest.Get(url))
        {
            yield return req.SendWebRequest();

            if (req.result == UnityWebRequest.Result.Success)
            {
                callback?.Invoke(req.downloadHandler.text);
            }
            else if (!yaReintento && req.responseCode == 401 && FirebaseAuthREST.Instance != null)
            {
                bool renovado = false;
                yield return FirebaseAuthREST.Instance.RefrescarToken(ok => renovado = ok);
                if (renovado)
                {
                    yield return RutinaObtenerTableros(callback, true);
                    yield break;
                }

                // Si no había refreshToken (sesión antigua caducada), redirigir a Login para renovar credenciales limpiamente
                Debug.LogWarning("[FirebaseManager] Token expirado sin refreshToken. Cerrando sesión para reautenticar.");
                FirebaseAuthREST.Instance.CerrarSesion();
                callback?.Invoke("__AUTH_EXPIRED__");
            }
            else
            {
                Debug.LogError($"Error al obtener tableros ({req.responseCode}): {req.error}");
                callback?.Invoke(null);
            }
        }
    }

    /// <summary>
    /// Actualiza únicamente el nombre de un tablero en Firebase.
    /// </summary>
    public IEnumerator ActualizarNombreTablero(string tableroId, string nuevoTitulo, Action<bool> onComplete)
    {
        // Validamos que exista un usuario autenticado
        if (FirebaseAuthREST.Instance == null || string.IsNullOrEmpty(FirebaseAuthREST.Instance.CurrentUserId))
        {
            Debug.LogError("FirebaseManager: No hay un usuario activo para actualizar.");
            onComplete?.Invoke(false);
            yield break;
        }

        // Se actualiza el nodo /nombre.json del tablero
        string url = $"{ObtenerRutaUsuario()}tableros/{tableroId}/nombre.json{ObtenerParametroAuth()}";
        
        string jsonBody = $"\"{nuevoTitulo.Replace("\"", "\\\"")}\"";
        byte[] bodyRaw = Encoding.UTF8.GetBytes(jsonBody);

        using (UnityWebRequest request = new UnityWebRequest(url, "PUT"))
        {
            request.uploadHandler = new UploadHandlerRaw(bodyRaw);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");

            yield return request.SendWebRequest();

            if (request.result == UnityWebRequest.Result.Success)
            {
                Debug.Log($"Tablero {tableroId} actualizado a '{nuevoTitulo}'.");
                onComplete?.Invoke(true);
            }
            else
            {
                Debug.LogError($"Error al actualizar tablero ({request.responseCode}): {request.error} | {request.downloadHandler.text}");
                onComplete?.Invoke(false);
            }
        }
    }

    /// <summary>
    /// Elimina el nodo completo de un tablero en Firebase.
    /// </summary>
    public IEnumerator EliminarTablero(string tableroId, Action<bool> onComplete)
    {
        if (FirebaseAuthREST.Instance == null || string.IsNullOrEmpty(FirebaseAuthREST.Instance.CurrentUserId))
        {
            Debug.LogError("FirebaseManager: No hay un usuario activo para eliminar.");
            onComplete?.Invoke(false);
            yield break;
        }

        string url = $"{ObtenerRutaUsuario()}tableros/{tableroId}.json{ObtenerParametroAuth()}";

        using (UnityWebRequest request = UnityWebRequest.Delete(url))
        {
            request.downloadHandler = new DownloadHandlerBuffer();

            yield return request.SendWebRequest();

            if (request.result == UnityWebRequest.Result.Success)
            {
                Debug.Log($"Tablero {tableroId} eliminado de Firebase.");
                onComplete?.Invoke(true);
            }
            else
            {
                Debug.LogError($"Error al eliminar tablero ({request.responseCode}): {request.error} | {request.downloadHandler.text}");
                onComplete?.Invoke(false);
            }
        }
    }
}