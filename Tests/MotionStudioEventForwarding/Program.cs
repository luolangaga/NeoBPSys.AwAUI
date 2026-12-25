using NeoBPSys.AwAUI;
AppContext.SetData("NeoBPSys.CaptureProfileRoot",Path.Combine(args[2],"SyntheticAppData"));
return await MainView.Run(args[0],args[1],args[2]);
