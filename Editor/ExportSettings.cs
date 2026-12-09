using System;
using System.Collections.Generic;
using UnityEngine;

namespace VRChatToSbox
{
    /// <summary>
    /// What one export is asked to do.
    /// </summary>
    [Serializable]
    public sealed class ExportSettings
    {
        /// <summary>The avatar's root in the scene (it has the Animator).</summary>
        public GameObject Avatar;

        /// <summary>The s&amp;box project's Assets folder, absolute.</summary>
        public string SboxAssetsFolder;

        /// <summary>Folder name and file name of the avatar inside the project: letters, digits and underscores.</summary>
        public string AvatarName;

        /// <summary>Run VRCFury, NDMF and the other VRChat build hooks on the copy before reading it.</summary>
        public bool RunBuildTools = true;

        /// <summary>Let avatar optimizers that merge meshes and replace shaders run. Off keeps the Poiyomi materials readable.</summary>
        public bool RunOptimizers = false;

        /// <summary>
        /// Play the avatar's FX controller to its resting state first, so the outfit exported is the one the avatar
        /// loads with in VRChat and not everything that is enabled in the scene.
        /// </summary>
        public bool ApplyDefaultToggles = true;

        /// <summary>Textures larger than this are scaled down.</summary>
        public int MaxTextureSize = 2048;

        /// <summary>Export the blend shapes as morphs.</summary>
        public bool ExportBlendShapes = true;

        /// <summary>When set, only the blend shapes with these names are exported.</summary>
        [NonSerialized] public HashSet<string> BlendShapeFilter;

        /// <summary>
        /// Take a picture of the avatar for a game's menus: <see cref="AvatarPicture.FileName"/> next to an avatar written
        /// into an s&amp;box project, or sent to the avatar server after the avatar.
        /// </summary>
        public bool TakePicture = true;

        /// <summary>Blend shapes that move no vertex further than this (in metres) are dropped.</summary>
        public float BlendShapeEpsilon = 0.00001f;

        /// <summary>
        /// Replace the toon shader and the avatar code of the s&amp;box project with the package's when they differ. Off, they
        /// are only installed when missing.
        /// </summary>
        public bool UpdateProjectFiles = false;

        /// <summary>
        /// When set, the avatar is written as one bundle to this file, for an avatar server, and nothing is written into an
        /// s&amp;box project.
        /// </summary>
        public string BundlePath;

        /// <summary>
        /// When set, the avatar is written as a bundle and sent to the avatar server at this address, as the player this
        /// Unity is linked as (<see cref="AvatarServer"/>). Nothing is written into an s&amp;box project.
        /// </summary>
        public string ServerUrl;

        /// <summary>The avatar on the server this export is the next version of. Empty: a new avatar.</summary>
        public string ServerAvatarId;

        /// <summary>
        /// <see cref="ServerAvatarId"/> is what this machine remembers of an earlier upload, not what a person chose: when
        /// the server no longer has that avatar, a new one is made.
        /// </summary>
        public bool ServerAvatarIsRemembered;

        /// <summary>Who may wear the uploaded avatar: "private" (its owner) or "public". Empty leaves an existing avatar's as it is.</summary>
        public string ServerVisibility;

        /// <summary>The avatar's name on the server, which players see. Empty: the object's name in Unity.</summary>
        public string ServerName;

        /// <summary>The folder the avatar's files go in, relative to Assets.</summary>
        public string RelativeFolder => "avatars/" + AvatarName;
    }

    /// <summary>
    /// What an export did, for the window and the batch entry point.
    /// </summary>
    public sealed class ExportReport
    {
        public bool Success;
        public string OutputFolder;

        /// <summary>The bundle's file, when one was written.</summary>
        public string BundlePath;

        /// <summary>The avatar on the server, when one was uploaded.</summary>
        public ServerAvatar Uploaded;
        public readonly List<string> Infos = new List<string>();
        public readonly List<string> Warnings = new List<string>();
        public readonly List<string> Errors = new List<string>();

        public void Info( string text ) { Infos.Add( text ); Debug.Log( "[Avatar export] " + text ); }
        public void Warn( string text ) { if ( !Warnings.Contains( text ) ) { Warnings.Add( text ); Debug.LogWarning( "[Avatar export] " + text ); } }
        public void Error( string text ) { Errors.Add( text ); Debug.LogError( "[Avatar export] " + text ); }
    }
}
