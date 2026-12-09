using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

namespace VRChatToSbox
{
    /// <summary>
    /// An avatar server said no, or could not be reached. The message is for the person exporting.
    /// </summary>
    public sealed class AvatarServerException : Exception
    {
        /// <summary>The server's own word for what went wrong ("no_session", "too_large"...), or nothing.</summary>
        public string Code { get; }

        public AvatarServerException( string message, string code = "" ) : base( message )
        {
            Code = code ?? "";
        }
    }

    /// <summary>An avatar the linked player has on the server.</summary>
    [Serializable]
    public sealed class ServerAvatar
    {
        public string id;
        public string name;
        public string visibility;
        public int version;
        public long size;
        public bool disabled;
        public string disabledReason;
        public int triangles;
    }

    /// <summary>
    /// The exporter's side of an avatar server: linking this Unity to a player's account, and uploading bundles as that
    /// player. Documentation~/avatar-server.md describes the requests.
    ///
    /// The exporter never sees the player's Steam account. It shows a code, the player types it in the game, and the
    /// server hands the exporter a token that can upload and list that player's avatars and nothing else. The token is
    /// kept in Unity's editor preferences of this machine, never in the project.
    /// </summary>
    public static class AvatarServer
    {
        /// <summary>When set, the token batch mode uploads with, in place of the one the window saved.</summary>
        public const string TokenVariable = "VRCHAT_TO_SBOX_SERVER_TOKEN";

        private const string TokenPref = "VRChatToSbox.Server.Token.";
        private const string PlayerPref = "VRChatToSbox.Server.Player.";
        private const string AvatarPref = "VRChatToSbox.Server.Avatar.";

        [Serializable]
        private sealed class ErrorReply
        {
            public string error;
            public string message;
        }

        [Serializable]
        private sealed class InfoReply
        {
            public string name;
            public int bundleVersion;
            public long maxBundleBytes;
        }

        [Serializable]
        private sealed class LinkStartReply
        {
            public string code;
            public string poll;
        }

        [Serializable]
        private sealed class LinkPollRequest
        {
            public string poll;
        }

        [Serializable]
        private sealed class LinkPollReply
        {
            public string status;
            public string token;
            public long steamId;
        }

        [Serializable]
        private sealed class MineReply
        {
            public long steamId;
            public ServerAvatar[] avatars;
        }

        /// <summary>A link that waits for the player to type its code in the game.</summary>
        public sealed class PendingLink
        {
            public string Url;
            public string Code;
            public string Poll;
        }

        /// <summary>What the server says of itself.</summary>
        public sealed class Info
        {
            public string Name;
            public long MaxBundleBytes;
        }

        // ------------------------------------------------------------------------------------------------------------
        // The address, and what is kept for it on this machine

        /// <summary>
        /// An address a person may give: https, or http for a server on this very machine. Null when it is not one,
        /// with <paramref name="problem"/> saying why.
        /// </summary>
        public static string CleanUrl( string url, out string problem )
        {
            problem = null;
            url = ( url ?? "" ).Trim().TrimEnd( '/' );
            if ( url.Length == 0 ) return null;

            if ( !Uri.TryCreate( url, UriKind.Absolute, out var uri ) || string.IsNullOrEmpty( uri.Host ) )
            {
                problem = "This is not an address. An avatar server's address looks like https://avatars.example.org.";
                return null;
            }

            // Without TLS, anyone on the way reads the token: only a server on this machine goes without
            if ( uri.Scheme != "https" && !( uri.Scheme == "http" && uri.IsLoopback ) )
            {
                problem = "An avatar server's address starts with https://.";
                return null;
            }

            if ( !string.IsNullOrEmpty( uri.Query ) || !string.IsNullOrEmpty( uri.Fragment ) || !string.IsNullOrEmpty( uri.UserInfo ) )
            {
                problem = "An avatar server's address has no '?', no '#' and no password.";
                return null;
            }

            return uri.AbsoluteUri.TrimEnd( '/' );
        }

        /// <summary>The token this machine uploads to that server with, or null when it is not linked.</summary>
        public static string Token( string url )
        {
            var fromEnvironment = Environment.GetEnvironmentVariable( TokenVariable );
            if ( !string.IsNullOrEmpty( fromEnvironment ) ) return fromEnvironment.Trim();

            var token = EditorPrefs.GetString( TokenPref + url, "" );
            return token.Length > 0 ? token : null;
        }

        /// <summary>The SteamID of the player this machine is linked as on that server, or 0.</summary>
        public static long LinkedPlayer( string url )
        {
            return long.TryParse( EditorPrefs.GetString( PlayerPref + url, "" ), out var player ) ? player : 0;
        }

        /// <summary>The avatar on the server that an avatar of this name was last uploaded as, or null.</summary>
        public static string RememberedAvatar( string url, string avatarName )
        {
            var id = EditorPrefs.GetString( AvatarPref + url + "|" + avatarName, "" );
            return id.Length > 0 ? id : null;
        }

        public static void RememberAvatar( string url, string avatarName, string id )
        {
            EditorPrefs.SetString( AvatarPref + url + "|" + avatarName, id ?? "" );
        }

        // ------------------------------------------------------------------------------------------------------------
        // Linking

        public static Info ReadInfo( string url )
        {
            var reply = Json<InfoReply>( Send( url, "GET", "/v1/info", null, null, null, null ) );
            if ( reply == null || reply.bundleVersion == 0 ) throw new AvatarServerException( url + " does not answer like an avatar server." );
            if ( reply.bundleVersion != BundleWriter.Version )
            {
                throw new AvatarServerException( $"This server keeps avatars of format {reply.bundleVersion} and this exporter writes format {BundleWriter.Version}: one of them needs an update." );
            }

            return new Info { Name = reply.name, MaxBundleBytes = reply.maxBundleBytes };
        }

        /// <summary>
        /// Asks the server for a code to show. The player types it in the game; <see cref="FinishLink"/> then gets the token.
        /// </summary>
        public static PendingLink StartLink( string url )
        {
            ReadInfo( url );

            var reply = Json<LinkStartReply>( Send( url, "POST", "/v1/link/start", null, null, null, null ) );
            if ( reply == null || string.IsNullOrEmpty( reply.code ) || string.IsNullOrEmpty( reply.poll ) ) throw new AvatarServerException( "The server gave no code." );

            return new PendingLink { Url = url, Code = reply.code, Poll = reply.poll };
        }

        /// <summary>
        /// True once the player typed the code: this machine is linked, and the token is kept. False while the server
        /// still waits. Throws when the code ran out.
        /// </summary>
        public static bool FinishLink( PendingLink link )
        {
            var body = Encoding.UTF8.GetBytes( JsonUtility.ToJson( new LinkPollRequest { poll = link.Poll } ) );
            var reply = Json<LinkPollReply>( Send( link.Url, "POST", "/v1/link/poll", null, body, "application/json", null ) );
            if ( reply == null || reply.status != "linked" || string.IsNullOrEmpty( reply.token ) ) return false;

            EditorPrefs.SetString( TokenPref + link.Url, reply.token );
            EditorPrefs.SetString( PlayerPref + link.Url, reply.steamId.ToString() );
            return true;
        }

        /// <summary>
        /// Forgets the token, and tells the server to: it then opens nothing, even for who copied it.
        /// </summary>
        public static void Unlink( string url )
        {
            var token = EditorPrefs.GetString( TokenPref + url, "" );
            EditorPrefs.DeleteKey( TokenPref + url );
            EditorPrefs.DeleteKey( PlayerPref + url );
            if ( token.Length == 0 ) return;

            try
            {
                Send( url, "DELETE", "/v1/sessions/current", token, null, null, null );
            }
            catch ( AvatarServerException )
            {
                // The server is away or already forgot it: this machine forgot it anyway
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Avatars

        public static List<ServerAvatar> Mine( string url )
        {
            var reply = Json<MineReply>( Send( url, "GET", "/v1/avatars/mine", RequireToken( url ), null, null, null ) );
            return new List<ServerAvatar>( reply?.avatars ?? Array.Empty<ServerAvatar>() );
        }

        /// <summary>
        /// Sends a bundle: as a new avatar, or as the next version of the one of this number.
        /// </summary>
        /// <param name="visibility">"private", "public", or null to leave an existing avatar's as it is.</param>
        public static ServerAvatar Upload( string url, string avatarId, string name, string visibility, byte[] bundle, Action<float> progress )
        {
            var query = "?name=" + UnityWebRequest.EscapeURL( name ?? "" );
            if ( !string.IsNullOrEmpty( visibility ) ) query += "&visibility=" + UnityWebRequest.EscapeURL( visibility );

            var path = string.IsNullOrEmpty( avatarId ) ? "/v1/avatars" + query : "/v1/avatars/" + UnityWebRequest.EscapeURL( avatarId ) + query;
            var reply = Json<ServerAvatar>( Send( url, string.IsNullOrEmpty( avatarId ) ? "POST" : "PUT", path, RequireToken( url ), bundle, "application/octet-stream", progress ) );
            if ( reply == null || string.IsNullOrEmpty( reply.id ) ) throw new AvatarServerException( "The server did not say what it stored." );

            return reply;
        }

        /// <summary>
        /// Sends the picture menus show for an avatar of the linked player: a PNG or JPEG file. It replaces the one before.
        /// </summary>
        public static void SetPicture( string url, string avatarId, byte[] picture, string contentType )
        {
            Send( url, "PUT", "/v1/avatars/" + UnityWebRequest.EscapeURL( avatarId ) + "/thumbnail", RequireToken( url ), picture, contentType, null );
        }

        private static string RequireToken( string url )
        {
            return Token( url ) ?? throw new AvatarServerException( "This Unity is not linked to the avatar server yet.", "no_session" );
        }

        // ------------------------------------------------------------------------------------------------------------
        // Requests

        private static T Json<T>( string text ) where T : class
        {
            try
            {
                return string.IsNullOrEmpty( text ) ? null : JsonUtility.FromJson<T>( text );
            }
            catch ( ArgumentException )
            {
                return null;
            }
        }

        // The editor waits for the answer: an export is something a person watches. Uploads show a bar and can be cancelled.
        private static string Send( string url, string method, string path, string token, byte[] body, string contentType, Action<float> progress )
        {
            using ( var request = new UnityWebRequest( url + path, method ) )
            {
                request.downloadHandler = new DownloadHandlerBuffer();
                request.timeout = body != null && body.Length > 1024 * 1024 ? 3600 : 30;
                request.redirectLimit = 0;

                if ( body != null )
                {
                    request.uploadHandler = new UploadHandlerRaw( body ) { contentType = contentType };
                }

                if ( !string.IsNullOrEmpty( token ) ) request.SetRequestHeader( "Authorization", "Bearer " + token );

                var operation = request.SendWebRequest();
                while ( !operation.isDone )
                {
                    progress?.Invoke( request.uploadProgress );
                    Thread.Sleep( 20 );
                }

                var text = request.downloadHandler.text;
                if ( request.result == UnityWebRequest.Result.Success ) return text;

                if ( request.result == UnityWebRequest.Result.ProtocolError )
                {
                    var error = Json<ErrorReply>( text );

                    if ( error?.error == "no_session" )
                    {
                        throw new AvatarServerException( "The link to the avatar server ran out, or was undone. Link this Unity again.", error.error );
                    }

                    if ( request.responseCode == 429 && string.IsNullOrEmpty( error?.message ) ) throw new AvatarServerException( "The avatar server asks to slow down. Try again in a minute.", "slow_down" );
                    throw new AvatarServerException( string.IsNullOrEmpty( error?.message ) ? $"The avatar server answered {request.responseCode}." : error.message, error?.error );
                }

                throw new AvatarServerException( $"The avatar server at {url} cannot be reached: {request.error}" );
            }
        }
    }
}
