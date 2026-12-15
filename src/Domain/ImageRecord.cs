using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace MedVision.AnnotationViewer
{
    internal sealed class ImageRecord
    {
        public ImageRecord(
            string imagePath,
            string annotationPath,
            string annotationKind,
            int shapeCount,
            string displayName,
            Dictionary<int, string> classNames,
            float[] scores = null)
        {
            ImagePath = imagePath;
            AnnotationPath = annotationPath;
            AnnotationKind = annotationKind;
            ShapeCount = shapeCount;
            DisplayName = displayName;
            ClassNames = new Dictionary<int, string>(classNames);
            predictionScores = scores;
        }

        public string ImagePath { get; private set; }

        public string AnnotationPath { get; private set; }

        public string AnnotationKind { get; private set; }

        public int ShapeCount { get; private set; }

        // Cache scores only. Slider changes must not reopen every file in the library.
        private readonly float[] predictionScores;
        public bool HasScores { get { return predictionScores != null && predictionScores.Length > 0; } }

        public int CountAtThreshold(float threshold)
        {
            if (!HasScores || threshold <= 0) return ShapeCount;
            int count = ShapeCount;
            foreach (float score in predictionScores)
                if (score < threshold) count--;
            return count;
        }

        public string DisplayName { get; private set; }

        public Dictionary<int, string> ClassNames { get; private set; }
    }
}
