pipeline {
    agent any

    environment {
        ASSIGNMENT_N = '4008'
        IMAGE_SERVICE_A = 'scm-4008-service-a:latest'
        IMAGE_SERVICE_B = 'scm-4008-service-b:latest'
        K8S_NAMESPACE = 'scm-4008'
    }

    stages {
        stage('Checkout') {
            steps {
                echo 'Checking out source code...'
                checkout scm
            }
        }

        stage('Build Solution') {
            steps {
                echo 'Restoring and building .NET solution...'
                script {
                    if (isUnix()) {
                        sh 'dotnet restore SCM-4008.sln'
                        sh 'dotnet build SCM-4008.sln -c Release --no-restore'
                    } else {
                        bat 'dotnet restore SCM-4008.sln'
                        bat 'dotnet build SCM-4008.sln -c Release --no-restore'
                    }
                }
            }
        }

        stage('Run Unit & Integration Tests') {
            steps {
                echo 'Running automated test suite...'
                script {
                    if (isUnix()) {
                        sh 'dotnet test Tests/Tests.csproj -c Release --no-build --logger "console;verbosity=normal"'
                    } else {
                        bat 'dotnet test Tests/Tests.csproj -c Release --no-build --logger "console;verbosity=normal"'
                    }
                }
            }
        }

        stage('Build Docker Images') {
            steps {
                echo 'Building Docker container images...'
                script {
                    if (isUnix()) {
                        sh "docker build -t ${IMAGE_SERVICE_B} -f ServiceB/Dockerfile ."
                        sh "docker build -t ${IMAGE_SERVICE_A} -f ServiceA/Dockerfile ."
                    } else {
                        bat "docker build -t %IMAGE_SERVICE_B% -f ServiceB/Dockerfile ."
                        bat "docker build -t %IMAGE_SERVICE_A% -f ServiceA/Dockerfile ."
                    }
                }
            }
        }

        stage('Deploy to Kubernetes') {
            steps {
                echo 'Deploying to Kubernetes namespace scm-4008...'
                script {
                    if (isUnix()) {
                        sh 'kubectl apply -f k8s/namespace.yaml'
                        sh 'kubectl apply -f k8s/secret.yaml'
                        sh 'kubectl apply -f k8s/service-b.yaml'
                        sh 'kubectl apply -f k8s/service-a.yaml'
                        sh 'kubectl rollout status deployment/service-b -n scm-4008 --timeout=120s'
                        sh 'kubectl rollout status deployment/service-a -n scm-4008 --timeout=120s'
                    } else {
                        bat 'kubectl apply -f k8s/namespace.yaml'
                        bat 'kubectl apply -f k8s/secret.yaml'
                        bat 'kubectl apply -f k8s/service-b.yaml'
                        bat 'kubectl apply -f k8s/service-a.yaml'
                        bat 'kubectl rollout status deployment/service-b -n scm-4008 --timeout=120s'
                        bat 'kubectl rollout status deployment/service-a -n scm-4008 --timeout=120s'
                    }
                }
            }
        }
    }

    post {
        always {
            echo "CI/CD Pipeline execution finished."
        }
        success {
            echo "Pipeline succeeded! All tests passed and services deployed to scm-4008."
        }
        failure {
            echo "Pipeline failed! Deployment stopped."
        }
    }
}
