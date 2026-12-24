// Plusieurs tests remplacent les points de rendu globaux (VectorRender.Rasterizer, TextObject.Measurer) : pas d'exécution en parallèle.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
