using System.Numerics;

static class Wing
{
    // Fixed topology. The shader sweeps both surfaces along the same leading edge.
    public static void Build(List<Vertex> vertices,List<int> solid,List<int> membrane,uint joint)
    {
        foreach(int side in new[]{-1,1})
        {
            Grid(solid,28,9);
            Grid(membrane,36,8);
            void Grid(List<int> indices,int rows,int kind)
            {
                const int spans=96;
                for(int i=0;i<=spans;i++)
                for(int j=0;j<=rows;j++)
                {
                    int a=vertices.Count,b=a-rows-1;
                    vertices.Add(new(new(1-MathF.Pow(1-(float)i/spans,1.5f),(float)j/rows,side),default,Vector3.UnitY,joint,kind));
                    if(i==0 || j==0) continue;
                    indices.AddRange(new[]{a,b,b-1,a,b-1,a-1,a,b-1,b,a,a-1,b-1});
                }
            }
        }
    }
}
