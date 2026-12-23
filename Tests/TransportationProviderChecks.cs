using PlayerNavManager.Navigation;
internal static class TransportationProviderChecks
{
    internal static void Run()
    {
        string root=Path.Combine(Path.GetTempPath(),"PN-provider-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        try
        {
            string catalog=Path.Combine(root,"providers.tsv");File.WriteAllText(catalog,"PNPROV1\n");
            if(TransportationProviderCatalog.Read(catalog).Length!=0)throw new Exception("Empty provider catalog invalid.");
            string row=string.Join('\t',"outpost:test","outpost","npc","Conquest Overseer","-1","100","1.25","2.5","3.75","101","outpost:101","rank>=1","region_control","gil","1000","0.65","trusted_dataset","source-ref-001","candidate","");
            File.AppendAllText(catalog,row+"\n");var parsed=TransportationProviderCatalog.Read(catalog);
            if(parsed.Length!=1||parsed[0].Candidate?.X!=1.25f||parsed[0].Status!="candidate")throw new Exception("Provider parse failed.");
            string dup=Path.Combine(root,"duplicate.tsv");File.WriteAllText(dup,"PNPROV1\n"+row+"\n"+row+"\n");
            try{TransportationProviderCatalog.Read(dup);throw new Exception("Duplicate provider accepted.");}catch(InvalidDataException){}
            string input=Path.Combine(root,"snapshot.tsv");File.WriteAllText(input,"PNOBS1\nsnap:001\t2026-12-23T09:00:00Z\t100\t1234\t7\tConquest Overseer\t1.25\t2.5\t3.75\twindower_entity\tlocal-capture-001\n");
            string output=Path.Combine(root,"Catalogs","observed-npcs.tsv");
            if(TransportationProviderCatalog.ImportSnapshots(input,output)!=1||TransportationProviderCatalog.ReadSnapshots(output).Length!=1)throw new Exception("Snapshot import failed.");
            try{TransportationProviderCatalog.ImportSnapshots(input,output);throw new Exception("Duplicate snapshot import accepted.");}catch(InvalidDataException){}
            Console.WriteLine("Provider catalog validation and NPC snapshot import passed.");
        }
        finally{Directory.Delete(root,true);}
    }
}
