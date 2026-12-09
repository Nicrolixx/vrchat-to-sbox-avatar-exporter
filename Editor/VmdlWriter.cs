using System.Collections.Generic;
using System.Text;

namespace VRChatToSbox
{
    /// <summary>
    /// The ModelDoc file that turns the mesh file into a model: where each material is, a bind pose animation (a model
    /// needs one for its morphs to play), the lip sync frames and every bone kept.
    /// </summary>
    internal static class VmdlWriter
    {
        /// <summary>The engine's lip sync frames, in the order VRChat lists its visemes.</summary>
        public static readonly string[] VisemeFrames =
        {
            "viseme_sil", "viseme_PP", "viseme_FF", "viseme_TH", "viseme_DD", "viseme_KK", "viseme_CH", "viseme_SS",
            "viseme_NN", "viseme_RR", "viseme_AA", "viseme_E", "viseme_I", "viseme_O", "viseme_U",
        };

        /// <param name="meshFile">The mesh file's path from the project's Assets.</param>
        /// <param name="materials">Each material's name in the mesh file, and its .vmat path from the project's Assets.</param>
        /// <param name="visemes">The morph of each of the 15 visemes, empty where the avatar has none, or null.</param>
        public static string Build( string meshFile, IList<KeyValuePair<string, string>> materials, IList<string> visemes )
        {
            var t = new StringBuilder();
            t.Append( "<!-- kv3 encoding:text:version{e21c7f3c-8a33-41c5-9977-a76d3a32aa0d} format:modeldoc30:version{8c2d7a91-9c42-4bf0-883a-5a3b1762d4f1} -->\n" );
            t.Append( "{\n" );
            t.Append( "\trootNode = \n" );
            t.Append( "\t{\n" );
            t.Append( "\t\t_class = \"RootNode\"\n" );
            t.Append( "\t\tchildren = \n" );
            t.Append( "\t\t[\n" );

            t.Append( "\t\t\t{\n" );
            t.Append( "\t\t\t\t_class = \"MaterialGroupList\"\n" );
            t.Append( "\t\t\t\tchildren = \n" );
            t.Append( "\t\t\t\t[\n" );
            t.Append( "\t\t\t\t\t{\n" );
            t.Append( "\t\t\t\t\t\t_class = \"DefaultMaterialGroup\"\n" );
            t.Append( "\t\t\t\t\t\tremaps = \n" );
            t.Append( "\t\t\t\t\t\t[\n" );
            foreach ( var material in materials )
            {
                t.Append( "\t\t\t\t\t\t\t{\n" );
                t.Append( "\t\t\t\t\t\t\t\tfrom = \"" ).Append( material.Key ).Append( ".vmat\"\n" );
                t.Append( "\t\t\t\t\t\t\t\tto = \"" ).Append( material.Value ).Append( "\"\n" );
                t.Append( "\t\t\t\t\t\t\t},\n" );
            }

            t.Append( "\t\t\t\t\t\t]\n" );
            t.Append( "\t\t\t\t\t\tuse_global_default = false\n" );
            t.Append( "\t\t\t\t\t\tglobal_default_material = \"\"\n" );
            t.Append( "\t\t\t\t\t},\n" );
            t.Append( "\t\t\t\t]\n" );
            t.Append( "\t\t\t},\n" );

            t.Append( "\t\t\t{\n" );
            t.Append( "\t\t\t\t_class = \"RenderMeshList\"\n" );
            t.Append( "\t\t\t\tchildren = \n" );
            t.Append( "\t\t\t\t[\n" );
            t.Append( "\t\t\t\t\t{\n" );
            t.Append( "\t\t\t\t\t\t_class = \"RenderMeshFile\"\n" );
            t.Append( "\t\t\t\t\t\tname = \"avatar\"\n" );
            t.Append( "\t\t\t\t\t\tfilename = \"" ).Append( meshFile ).Append( "\"\n" );
            t.Append( "\t\t\t\t\t\timport_translation = [ 0.0, 0.0, 0.0 ]\n" );
            t.Append( "\t\t\t\t\t\timport_rotation = [ 0.0, 0.0, 0.0 ]\n" );
            t.Append( "\t\t\t\t\t\timport_scale = 1.0\n" );
            t.Append( "\t\t\t\t\t\talign_origin_x_type = \"None\"\n" );
            t.Append( "\t\t\t\t\t\talign_origin_y_type = \"None\"\n" );
            t.Append( "\t\t\t\t\t\talign_origin_z_type = \"None\"\n" );
            t.Append( "\t\t\t\t\t\tparent_bone = \"\"\n" );
            t.Append( "\t\t\t\t\t\timport_filter = \n" );
            t.Append( "\t\t\t\t\t\t{\n" );
            t.Append( "\t\t\t\t\t\t\texclude_by_default = false\n" );
            t.Append( "\t\t\t\t\t\t\texception_list = [  ]\n" );
            t.Append( "\t\t\t\t\t\t}\n" );
            t.Append( "\t\t\t\t\t},\n" );
            t.Append( "\t\t\t\t]\n" );
            t.Append( "\t\t\t},\n" );

            t.Append( "\t\t\t{\n" );
            t.Append( "\t\t\t\t_class = \"AnimationList\"\n" );
            t.Append( "\t\t\t\tchildren = \n" );
            t.Append( "\t\t\t\t[\n" );
            t.Append( "\t\t\t\t\t{\n" );
            t.Append( "\t\t\t\t\t\t_class = \"AnimBindPose\"\n" );
            t.Append( "\t\t\t\t\t\tname = \"bindPose\"\n" );
            AnimationFields( t );
            t.Append( "\t\t\t\t\t\tframe_count = 1\n" );
            t.Append( "\t\t\t\t\t\tframe_rate = 30\n" );
            t.Append( "\t\t\t\t\t},\n" );

            for ( var i = 0; visemes != null && i < VisemeFrames.Length && i < visemes.Count; i++ )
            {
                t.Append( "\t\t\t\t\t{\n" );
                t.Append( "\t\t\t\t\t\t_class = \"MorphFrame\"\n" );
                t.Append( "\t\t\t\t\t\tname = \"" ).Append( VisemeFrames[i] ).Append( "\"\n" );
                AnimationFields( t );
                if ( string.IsNullOrEmpty( visemes[i] ) )
                {
                    t.Append( "\t\t\t\t\t\tmorph_weights = [  ]\n" );
                }
                else
                {
                    t.Append( "\t\t\t\t\t\tmorph_weights = \n" );
                    t.Append( "\t\t\t\t\t\t[\n" );
                    t.Append( "\t\t\t\t\t\t\t{\n" );
                    t.Append( "\t\t\t\t\t\t\t\tmorph = \"" ).Append( visemes[i] ).Append( "\"\n" );
                    t.Append( "\t\t\t\t\t\t\t\tweight = 1.0\n" );
                    t.Append( "\t\t\t\t\t\t\t},\n" );
                    t.Append( "\t\t\t\t\t\t]\n" );
                }

                t.Append( "\t\t\t\t\t},\n" );
            }

            t.Append( "\t\t\t\t]\n" );
            t.Append( "\t\t\t\tdefault_root_bone_name = \"\"\n" );
            t.Append( "\t\t\t},\n" );

            // Without this the compiler drops the bones no vertex follows: twist-free humanoid bones, PhysBone tips
            t.Append( "\t\t\t{\n" );
            t.Append( "\t\t\t\t_class = \"BoneMarkupList\"\n" );
            t.Append( "\t\t\t\tbone_cull_type = \"None\"\n" );
            t.Append( "\t\t\t},\n" );

            t.Append( "\t\t]\n" );
            t.Append( "\t\tmodel_archetype = \"\"\n" );
            t.Append( "\t\tprimary_associated_entity = \"\"\n" );
            t.Append( "\t\tanim_graph_name = \"\"\n" );
            t.Append( "\t\tbase_model_name = \"\"\n" );
            t.Append( "\t}\n" );
            t.Append( "}\n" );
            return t.ToString();
        }

        private static void AnimationFields( StringBuilder t )
        {
            t.Append( "\t\t\t\t\t\tactivity_name = \"\"\n" );
            t.Append( "\t\t\t\t\t\tactivity_weight = 1\n" );
            t.Append( "\t\t\t\t\t\tweight_list_name = \"\"\n" );
            t.Append( "\t\t\t\t\t\tfade_in_time = 0.2\n" );
            t.Append( "\t\t\t\t\t\tfade_out_time = 0.2\n" );
            t.Append( "\t\t\t\t\t\tlooping = false\n" );
            t.Append( "\t\t\t\t\t\tdelta = false\n" );
            t.Append( "\t\t\t\t\t\tworldSpace = false\n" );
            t.Append( "\t\t\t\t\t\thidden = false\n" );
            t.Append( "\t\t\t\t\t\tanim_markup_ordered = false\n" );
            t.Append( "\t\t\t\t\t\tdisable_compression = false\n" );
            t.Append( "\t\t\t\t\t\tdisable_interpolation = false\n" );
            t.Append( "\t\t\t\t\t\tenable_scale = false\n" );
        }
    }
}
