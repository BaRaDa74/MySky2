using UnityEditor;

namespace AmplifyShaderEditor
{
	[System.Serializable]
	public class OptionsWindow
	{
		private AmplifyShaderEditorWindow m_parentWindow = null;

		public OptionsWindow( AmplifyShaderEditorWindow parentWindow )
		{
			m_parentWindow = parentWindow;
			//Load ();
		}

		public bool ColoredPorts
		{
			get { return Preferences.User.ColoredPorts; }
			set
			{
				Preferences.User.ColoredPorts = value;
				EditorPrefs.SetBool( Preferences.User.Keys.ColoredPorts, value );
			}
		}

		public bool MultiLinePorts
		{
			get { return Preferences.User.MultiLinePorts; }
			set
			{
				Preferences.User.MultiLinePorts = value;
				EditorPrefs.SetBool( Preferences.User.Keys.MultiLinePorts, value );
			}
		}
		public AmplifyShaderEditorWindow ParentWindow { get { return m_parentWindow; } set { m_parentWindow = value; } }
	}
}
